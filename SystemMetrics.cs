using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
static class SystemMetrics
{
    [StructLayout(LayoutKind.Sequential)] struct Memory { public uint Length, Load; public ulong Total, Available, TotalPage, AvailablePage, Virtual, AvailableVirtual, Extended; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory data);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    static long oldIdle, oldTotal;
    public static string Read()
    {
        string cpu = "CPU —";
        if (GetSystemTimes(out long idle, out long kernel, out long user)) {
            long total = kernel + user, delta = total - oldTotal;
            if (oldTotal != 0 && delta > 0) cpu = $"CPU {Math.Clamp(100.0 * (delta - idle + oldIdle) / delta, 0, 100):0}%";
            oldIdle = idle; oldTotal = total;
        }
        var memory = new Memory { Length = (uint)Marshal.SizeOf<Memory>() };
        return cpu + (GlobalMemoryStatusEx(ref memory) ? $"    内存 {(memory.Total - memory.Available) / 1073741824.0:0.0}/{memory.Total / 1073741824.0:0.#} GB" : "    内存 —");
    }
    public static async Task<(string text, string tip)> Gpu()
    {
        try {
            var start = new ProcessStartInfo("nvidia-smi.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("--query-gpu=name,utilization.gpu,memory.used,memory.total"); start.ArgumentList.Add("--format=csv,noheader,nounits");
            using var p = Process.Start(start)!; var read = p.StandardOutput.ReadToEndAsync(); var error = p.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try { await p.WaitForExitAsync(timeout.Token); } catch (OperationCanceledException) { p.Kill(true); await p.WaitForExitAsync(); return ("GPU —", "显卡采样超时"); }
            var lines = await read; await error;
            var data = lines.Split('\n')[0].Split(',').Select(s => s.Trim()).ToArray();
            if (p.ExitCode == 0 && data.Length == 4 && double.TryParse(data[2], CultureInfo.InvariantCulture, out var used) && double.TryParse(data[3], CultureInfo.InvariantCulture, out var total))
                return ($"GPU {data[1]}%    显存 {used / 1024:0.0}/{total / 1024:0.#} GB", data[0] + "\n系统整体占用，每 3 秒更新");
        } catch { }
        return ("GPU —", "未检测到可读取的 NVIDIA 显卡");
    }
}
partial class Box
{
    void SetupPerformance(DockPanel foot)
    {
        var text = T("", 12, Palette.Muted);
        text.TextAlignment = TextAlignment.Right;
        text.Margin = new(16, 0, 16, 0);
        foot.Children.Add(text);
        string cpu = "CPU —", gpu = "GPU —";
        void Fit()
        {
            text.Text = text.ActualWidth switch {
                >= 390 => cpu + "    " + gpu,
                >= 145 => cpu.Split("    ")[0] + "    " + gpu.Split("    ")[0],
                >= 65 => cpu.Split("    ")[0],
                _ => ""
            };
        }
        text.SizeChanged += (_, _) => Fit();
        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; bool busy = false;
        async void Sample()
        {
            if (busy) return; busy = true;
            try {
                cpu = SystemMetrics.Read();
                var sample = await SystemMetrics.Gpu();
                gpu = sample.text;
                Fit();
                text.ToolTip = $"{cpu}\n{gpu}\nCPU、内存和显卡均为整机占用\n{sample.tip}";
            }
            finally { busy = false; }
        }
        clock.Tick += (_, _) => Sample(); Loaded += (_, _) => { Sample(); clock.Start(); }; Closed += (_, _) => clock.Stop();
    }
}
