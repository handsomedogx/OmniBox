global using System.IO;
global using System.Diagnostics;
global using System.Globalization;
using Whisper.net;
using System.Text;
using System.Text.Json;

record Job(int Tool, string File, string OutputOverride, string Ext, double Start = 0, double End = 0, bool Delete = false, int Quality = 80, string Lang = "zh", string Model = "", string[]? Pages = null, string Filter = "", int Width = 480, int Fps = 12, int Volume = 100, (double a, double b)[]? Ranges = null, int IconSize = 0, string? QwenPython = null)
{
    public string Dir => OutputOverride.Length == 0 ? Path.GetDirectoryName(Path.GetFullPath(File))! : OutputOverride;
}
static partial class Engine
{
    public static string MediaDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniBox", "media", "9.1");
    public static string Bin(string exe)
    {
        // In a self-extracting bundle BaseDirectory holds the unpacked files, not the original EXE.
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        foreach (var folder in new[] { exeDir, AppContext.BaseDirectory, MediaDir, @"C:\ffmpeg\bin" }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')))
        {
            var p = Path.Combine(folder, exe + ".exe");
            if (Path.IsPathFullyQualified(p) && File.Exists(p)) return p;
        }
        throw new Exception($"未找到 {exe}.exe，请在设置中下载媒体组件。");
    }
    static async Task<string> Run(string exe, params string[] args)
    {
        using var probeLimit = exe == "ffprobe" ? CancellationTokenSource.CreateLinkedTokenSource(StopToken) : null;
        probeLimit?.CancelAfter(TimeSpan.FromMinutes(1));
        var cancel = probeLimit?.Token ?? StopToken;
        cancel.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(Bin(exe)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        using var registration = StopProcessOnCancel(p, cancel);
        var err = p.StandardError.ReadToEndAsync();
        var text = new StringBuilder();
        double lastTime = -1;
        while (await p.StandardOutput.ReadLineAsync() is { } line) {
            if (exe != "ffmpeg") text.AppendLine(line);
            if (exe == "ffmpeg" && line.StartsWith("out_time_us=") && double.TryParse(line[12..], out var microseconds)
                && microseconds > lastTime && !cancel.IsCancellationRequested) {
                lastTime = microseconds;
                double? fraction = ffDuration.Value is > 0 ? Math.Clamp(microseconds / 1000000 / ffDuration.Value.Value, 0, 1) : null;
                Report(ffStage.Value ?? "媒体处理中", fraction);
            }
        }
        var output = text.ToString();
        await p.WaitForExitAsync();
        var msg = (await err).Trim();
        if (cancel.IsCancellationRequested && !StopToken.IsCancellationRequested)
            throw new TimeoutException("读取媒体信息超过 1 分钟，请检查文件是否可用。");
        cancel.ThrowIfCancellationRequested();
        if (p.ExitCode != 0) throw new Exception(msg.Length > 0 ? msg : "处理失败，请检查文件格式");
        return output;
    }
    static readonly AsyncLocal<double?> ffDuration = new();
    static readonly AsyncLocal<string?> ffStage = new();
    static async Task<string> FF(string src, string dst, params string[] args)
    {
        if (active.Value == null) return await Run("ffmpeg", ["-nostdin", "-v", "error", "-xerror", "-i", src, .. args, dst]);
        try { ffDuration.Value = (await Probe(src)).duration; }
        catch (Exception) when (!StopToken.IsCancellationRequested) { ffDuration.Value = null; }
        ffStage.Value = dst.EndsWith(".txt.wav", StringComparison.OrdinalIgnoreCase) || dst.EndsWith(".srt.wav", StringComparison.OrdinalIgnoreCase) ? "提取并转换音频" : "媒体处理中";
        if (args.Contains("-filter_complex")) ffDuration.Value = null;
        Report(ffStage.Value);
        try { return await Run("ffmpeg", ["-nostdin", "-v", "error", "-progress", "pipe:1", "-nostats", "-xerror", "-i", src, .. args, dst]); }
        finally { ffDuration.Value = null; ffStage.Value = null; }
    }
    public static async Task<(double duration, bool audio)> Probe(string src)
    {
        using var json = JsonDocument.Parse(await Run("ffprobe", "-v", "error", "-show_entries", "format=duration:stream=codec_type", "-of", "json", src));
        var root = json.RootElement;
        return (double.Parse(root.GetProperty("format").GetProperty("duration").GetString()!, CultureInfo.InvariantCulture),
        root.GetProperty("streams").EnumerateArray().Any(x => x.GetProperty("codec_type").GetString() == "audio"));
    }
    public static List<(double a, double b)> Plan(IEnumerable<(double a, double b)> ranges, double duration, bool delete)
    {
        List<(double a, double b)> merged = [];
        foreach (var (a, stop) in ranges.OrderBy(x => x.a))
        {
            double b = stop == 0 ? duration : Math.Min(stop, duration);
            if (!double.IsFinite(a + stop) || a < 0 || a >= b || stop > duration + .001) throw new Exception($"区间超出文件范围，总长 {duration:F3} 秒");
            if (merged.Count > 0 && a <= merged[^1].b) merged[^1] = (merged[^1].a, Math.Max(merged[^1].b, b));
            else merged.Add((a, b));
        }
        if (!delete) return merged;
        List<(double, double)> gaps = [];
        double cursor = 0;
        foreach (var (a, b) in merged) { if (a > cursor) gaps.Add((cursor, a)); cursor = b; }
        if (cursor < duration) gaps.Add((cursor, duration));
        return gaps;
    }
    static async Task Clip(Job j, string dst)
    {
        var (duration, audio) = await Probe(j.File);
        bool video = j.Tool == 0;
        if (!video && !audio) throw new Exception("没有音轨");
        var cuts = Plan(j.Ranges ?? [(j.Start, j.End)], duration, j.Delete);
        if (cuts.Count == 0) throw new Exception("删除后没有剩余内容");
        List<string> filters = [];
        string inputs = "";
        for (int i = 0; i < cuts.Count; i++)
        {
            var range = FormattableString.Invariant($"start={cuts[i].a}:end={cuts[i].b}");
            if (video) { filters.Add($"[0:V:0]trim={range},setpts=PTS-STARTPTS,pad=ceil(iw/2)*2:ceil(ih/2)*2[v{i}]"); inputs += $"[v{i}]"; }
            if (audio) { filters.Add($"[0:a:0]atrim={range},asetpts=PTS-STARTPTS[a{i}]"); inputs += $"[a{i}]"; }
        }
        filters.Add($"{inputs}concat=n={cuts.Count}:v={(video ? 1 : 0)}:a={(audio ? 1 : 0)}" + (video ? "[v]" : "") + (audio ? "[a]" : ""));
        List<string> args = ["-filter_complex", string.Join(';', filters)];
        if (video) args.AddRange(["-map", "[v]", "-c:v", "libx264", "-preset", "veryfast", "-pix_fmt", "yuv420p", "-movflags", "+faststart"]);
        if (audio) args.AddRange(["-map", "[a]"]);
        await FF(j.File, dst, args.ToArray());
    }
    static Task Word(string src, string dst)
    {
        var cancel = StopToken;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            try
            {
                cancel.ThrowIfCancellationRequested();
                dynamic app = Activator.CreateInstance(Type.GetTypeFromProgID("Word.Application") ?? throw new Exception("需要安装 Microsoft Word"))!;
                try
                {
                    app.AutomationSecurity = 3;
                    app.DisplayAlerts = 0;
                    dynamic doc = app.Documents.Open(src, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false, Visible: false, PasswordDocument: "");
                    try { cancel.ThrowIfCancellationRequested(); doc.ExportAsFixedFormat(dst, 17); }
                    finally { doc.Close(false); }
                }
                finally { app.Quit(false); }
                done.SetResult();
            }
            catch (Exception ex) { done.SetException(ex); }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        return done.Task;
    }
    static async Task Speech(Job j, string dst)
    {
        var wav = dst + ".wav";
        try
        {
            Report("提取并转换音频");
            await FF(j.File, wav, "-map", "0:a:0", "-ar", "16000", "-ac", "1", "-c:a", "pcm_s16le");
            if (j.QwenPython != null) { await Qwen.Run(j, wav, dst); return; }
            Report("加载 Whisper 模型");
            var (duration, _) = await Probe(wav);
            using var model = WhisperFactory.FromPath(j.Model);
            using var proc = model.CreateBuilder().WithLanguage(j.Lang).Build();
            using var stream = File.OpenRead(wav);
            using var writer = new StreamWriter(dst, false, new UTF8Encoding(true));
            int i = 0;
            await foreach (var s in proc.ProcessAsync(stream, StopToken))
            {
                Report("语音识别", duration > 0 ? Math.Clamp(s.End.TotalSeconds / duration, 0, 1) : null, $"已识别至 {s.End:hh\\:mm\\:ss}");
                if (string.IsNullOrWhiteSpace(s.Text)) continue;
                i++;
                if (j.Ext == "srt") writer.WriteLine($@"{i}
{s.Start:hh\:mm\:ss\,fff} --> {s.End:hh\:mm\:ss\,fff}");
                writer.WriteLine(s.Text.Trim());
                if (j.Ext == "srt") writer.WriteLine();
            }
            if (i == 0) throw new Exception("没有识别到语音");
        }
        finally { File.Delete(wav); }
    }
    public static async Task<string> Execute(Job j)
    {
        StopToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(j.Dir);
        if (j.Tool == 13) return RenderPdf(j); var temp = Path.Combine(j.Dir, $"omni-{Guid.NewGuid():N}.{j.Ext}");
        try
        {
            switch (j.Tool)
            {
                case 0: case 1: await Clip(j, temp); break;
                case 2: await FF(j.File, temp, j.Ext == "mp3" ? ["-map", "0:a:0", "-b:a", "192k"] : ["-map", "0:a:0"]); break;
                case 3:
                case 4:
                    List<string> args = ["-frames:v", "1", "-update", "1"];
                    if (j.Ext == "webp") args.AddRange(["-quality", j.Quality.ToString()]);
                    if (j.Ext == "jpg") args.AddRange(["-q:v", (2 + (100 - j.Quality) * 28 / 100).ToString()]);
                    await FF(j.File, temp, args.ToArray()); break;
                case 5: await Word(j.File, temp); break;
                case 6: await Speech(j, temp); break;
                default: await Extra(j, temp); break;
            }
            if (new FileInfo(temp).Length == 0) throw new Exception("输出为空");
            var stem = Path.Combine(j.Dir, Path.GetFileNameWithoutExtension(j.File) + "_OmniBox" + (j.IconSize == 0 ? "" : $"_{j.IconSize}x{j.IconSize}"));
            var dst = stem + "." + j.Ext;
            for (int n = 2; File.Exists(dst); n++) dst = $"{stem}_{n}.{j.Ext}";
            Report("保存结果");
            active.Value?.Publish();
            File.Move(temp, dst);
            return dst;
        }
        finally { File.Delete(temp); }
    }
}
