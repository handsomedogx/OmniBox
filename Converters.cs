

using SkiaSharp;
using PDFtoImage;

static partial class Engine
{
    static string RenderPdf(Job j)
    {
        string stem = Path.Combine(j.Dir, Path.GetFileNameWithoutExtension(j.File) + "_OmniBox");
        var tmp = Directory.CreateDirectory(Path.Combine(j.Dir, Guid.NewGuid().ToString("N"))).FullName;
        var outputs = new List<string>();
        try
        {
            using var pdf = File.OpenRead(j.File);
            foreach (var image in Conversion.ToImages(pdf, options: new RenderOptions(Dpi: j.Width)))
            {
                using (image)
                {
                    StopToken.ThrowIfCancellationRequested();
                    Report("渲染 PDF", detail: $"第 {outputs.Count + 1} 页");
                    var name = $"page-{outputs.Count + 1:D4}.{j.Ext}";
                    outputs.Add(name);
                    using var stream = File.Create(Path.Combine(tmp, name));
                    if (!image.Encode(stream, j.Ext == "png" ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 95)) throw new IOException("页面编码失败");
                }
            }
            if (outputs.Count == 0) throw new Exception("PDF 没有可导出的页面");
            var dst = stem;
            for (int i = 2; Path.Exists(dst); i++) dst = stem + "_" + i;
            active.Value?.Publish();
            Directory.Move(tmp, dst);
            return Path.Combine(dst, outputs[0]);
        }
        finally
        {
            if (Directory.Exists(tmp))
            {
                foreach (var name in outputs) File.Delete(Path.Combine(tmp, name));
                Directory.Delete(tmp);
            }
        }
    }
    public static Task<string> FrameSize(string file) => Run("ffprobe", "-v", "error", "-select_streams", "V:0", "-show_entries", "stream=width,height", "-of", "csv=p=0:s=x", file);
    public static Task PreviewImage(string file, string dst, bool full) => FF(file, dst, "-map", "0:V:0", "-frames:v", "1", "-vf", full ? "null" : "scale=960:640:force_original_aspect_ratio=decrease", "-update", "1");
    public static readonly int[] IconSizes = [16, 24, 32, 48, 64, 128, 256];
    static async Task Extra(Job j, string dst)
    {
        switch (j.Tool)
        {
            case 9:
                var frames = new List<byte[]>();
                int[] sizes = j.IconSize > 0 ? [j.IconSize] : IconSizes;
                var tmp = dst + ".png";
                try
                {
                    foreach (int size in sizes)
                    {
                        await FF(j.File, tmp, "-frames:v", "1", "-vf", $"format=rgba,scale={size}:{size}:force_original_aspect_ratio=decrease,pad={size}:{size}:(ow-iw)/2:(oh-ih)/2:color=black@0", "-update", "1");
                        frames.Add(File.ReadAllBytes(tmp)); File.Delete(tmp);
                    }
                }
                finally { File.Delete(tmp); }
                using (var writer = new BinaryWriter(File.Create(dst)))
                {
                    writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length);
                    int offset = 6 + 16 * sizes.Length;
                    for (int i = 0; i < sizes.Length; i++)
                    {
                        writer.Write((byte)sizes[i]); writer.Write((byte)sizes[i]); writer.Write((ushort)0);
                        writer.Write((ushort)1); writer.Write((ushort)32); writer.Write(frames[i].Length); writer.Write(offset); offset += frames[i].Length;
                    }
                    foreach (var frame in frames) writer.Write(frame);
                }
                break;
            case 10:
                await FF(j.File, dst, "-vf", j.Filter, "-frames:v", "1", "-update", "1"); break;
            case 11:
                var end = j.End > 0 ? j.End : (await Probe(j.File)).duration;
                if (end <= j.Start) throw new Exception("请选择有效的 GIF 区间");
                ffDuration.Value = end - j.Start;
                ffStage.Value = "生成 GIF";
                await Run("ffmpeg", "-nostdin", "-v", "error", "-progress", "pipe:1", "-nostats", "-ss", j.Start.ToString(CultureInfo.InvariantCulture), "-t", (end - j.Start).ToString(CultureInfo.InvariantCulture), "-i", j.File, "-an", "-filter_complex", $"[0:V:0]fps={j.Fps},scale='min(iw,{j.Width})':-1:flags=lanczos,split[a][b];[a]palettegen=stats_mode=single[p];[b][p]paletteuse=new=1:dither=bayer", "-loop", "0", dst); break;
            case 12:
                List<string> args = ["-map", "0:a:0", "-af", "volume=" + (j.Volume / 100.0).ToString(CultureInfo.InvariantCulture)];
                if (j.Ext == "mp4") args.AddRange(["-map", "0:V:0", "-c:v", "libx264", "-preset", "veryfast", "-c:a", "aac"]);
                await FF(j.File, dst, args.ToArray()); break;
            case 14:
                using (var doc = SKDocument.CreatePdf(dst) ?? throw new IOException("无法创建 PDF"))
                {
                    var scratch = dst + ".png";
                    try
                    {
                        foreach (var file in j.Pages ?? [j.File])
                        {
                            await FF(file, scratch, "-frames:v", "1", "-pix_fmt", "rgba", "-update", "1");
                            using var image = SKImage.FromEncodedData(scratch) ?? throw new IOException("图片解码失败");
                            var w = image.Width * .75f; var h = image.Height * .75f;
                            var canvas = doc.BeginPage(w, h);
                            canvas.Clear(SKColors.White);
                            canvas.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear));
                            doc.EndPage();
                            File.Delete(scratch);
                        }
                        doc.Close();
                    }
                    finally { File.Delete(scratch); }
                }
                break;
            default: throw new Exception("未知工具");
        }
    }
}






