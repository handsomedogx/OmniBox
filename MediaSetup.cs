using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows.Controls;
using System.Windows;
partial class Box
{
    const string MediaZip = "https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip";
    const string MediaSha = "B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD";
    CancellationTokenSource? setup;
    static bool MediaAvailable()
    {
        try { Engine.Bin("ffmpeg"); Engine.Bin("ffprobe"); return true; }
        catch { return false; }
    }
    void MediaPrompt()
    {
        var panel = new StackPanel();
        var hint = T("媒体工具需要 FFmpeg 和 FFprobe。仅在点击后从 Gyan 下载约 114 MB，不上传文件。", 13, Palette.Secondary);
        hint.TextWrapping = TextWrapping.Wrap;
        var buttons = Row(); buttons.Margin = new(0, 9, 0, 0);
        var download = B("下载媒体组件", () => { }, "Primary");
        var manual = B("手动下载", () => Open("https://www.gyan.dev/ffmpeg/builds/"));
        var cancel = B("取消", () => setup?.Cancel());
        buttons.Children.Add(download); manual.Margin = new(8, 0, 0, 0); buttons.Children.Add(manual); cancel.Margin = new(8, 0, 0, 0); buttons.Children.Add(cancel);
        var help = T("手动配置时，将 ffmpeg.exe 和 ffprobe.exe 放在 OmniBox.exe 旁，重新打开程序。", 12, Palette.Muted);
        help.Margin = new(0, 8, 0, 0); help.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(hint); panel.Children.Add(buttons); panel.Children.Add(help);
        Add(new Border { Background = C(Palette.Tint), Padding = new(15), Child = panel, CornerRadius = new(10) });
        void UpdateSetup()
        {
            bool ready = MediaAvailable();
            download.Visibility = setup == null && !ready ? Visibility.Visible : Visibility.Collapsed;
            cancel.Visibility = setup != null ? Visibility.Visible : Visibility.Collapsed;
            if (ready) { hint.Text = "媒体组件已就绪，可以开始处理文件。"; buttons.Visibility = help.Visibility = Visibility.Collapsed; }
            else if (setup != null) hint.Text = "正在下载媒体组件…";
        }
        var watch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        watch.Tick += (_, _) => { if (setup == null) { watch.Stop(); UpdateSetup(); if (!MediaAvailable()) hint.Text = "媒体组件未安装，可以重新下载。"; } };
        panel.Loaded += (_, _) => { UpdateSetup(); if (setup != null) watch.Start(); };
        panel.Unloaded += (_, _) => watch.Stop();
        download.Click += async (_, _) =>
        {
            if (setup != null) return;
            using var cts = setup = new CancellationTokenSource();
            UpdateSetup(); watch.Stop();
            var temp = Path.Combine(store, "download-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(temp);
                var zip = Path.Combine(temp, "media.zip");
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
                using var response = await client.GetAsync(MediaZip, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                response.EnsureSuccessStatusCode();
                await using (var src = await response.Content.ReadAsStreamAsync(cts.Token))
                await using (var file = File.Create(zip))
                {
                    byte[] data = new byte[131072]; int n; long last = 0;
                    while ((n = await src.ReadAsync(data, cts.Token)) > 0)
                    {
                        if (file.Position + n > 160 * 1024 * 1024) throw new IOException("下载大小异常");
                        await file.WriteAsync(data.AsMemory(0, n), cts.Token);
                        if (file.Position - last >= 262144) { last = file.Position; hint.Text = $"正在下载 FFmpeg   {last / 1048576.0:F1} / 114 MB"; }
                    }
                }
                hint.Text = "正在校验并解压…";
                await Task.Run(() => InstallMedia(temp, zip, cts.Token));
            }
            catch (OperationCanceledException) { hint.Text = "下载已取消或超时。"; }
            catch (Exception ex) { hint.Text = "下载未完成，可重试或手动配置。" + ex.Message; }
            finally
            {
                setup = null;
                try { foreach (var name in new[] { "media.zip", "ffmpeg.exe", "ffprobe.exe" }) File.Delete(Path.Combine(temp, name)); if (Directory.Exists(temp)) Directory.Delete(temp); } catch (IOException) { }
                UpdateSetup();
            }
        };
    }
    static void InstallMedia(string folder, string zip, CancellationToken token)
    {
        using (var stream = File.OpenRead(zip))
            if (Convert.ToHexString(SHA256.HashData(stream)) != MediaSha) throw new IOException("文件校验未通过。");
        using var archive = ZipFile.OpenRead(zip);
        foreach (var name in new[] { "ffmpeg.exe", "ffprobe.exe" })
        {
            token.ThrowIfCancellationRequested();
            archive.Entries.Single(e => e.FullName.EndsWith("/bin/" + name, StringComparison.OrdinalIgnoreCase)).ExtractToFile(Path.Combine(folder, name));
        }
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Engine.MediaDir);
        foreach (var name in new[] { "ffmpeg.exe", "ffprobe.exe" }) File.Move(Path.Combine(folder, name), Path.Combine(Engine.MediaDir, name), true);
    }
}
