using System.Windows;
using System.Windows.Controls;
partial class Box
{
    readonly Stopwatch taskWatch = new();
    TaskProgress taskProgress = new("准备文件");
    TextBlock? taskStage, taskElapsed, taskDetail, taskPercent;
    ProgressBar? taskBar;
    static string Elapsed(double seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(seconds >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss");
    Border TaskSurface(UIElement child, bool active = false) => new() { Child = child, Padding = new(20), Background = C(active ? "#191F30" : "#191C25"), BorderBrush = C(active ? "#39496D" : "#2A2F3D"), BorderThickness = new(1), CornerRadius = new(12) };
    static void Push(StackPanel panel, FrameworkElement item, int top = 10) { item.Margin = new(0, top, 0, 0); panel.Children.Add(item); }
    void RefreshTaskProgress()
    {
        if (screen != 5 || current == null || taskStage == null) return;
        taskStage.Text = taskProgress.Stage;
        taskElapsed!.Text = "已用时  " + Elapsed(taskWatch.Elapsed.TotalSeconds);
        taskDetail!.Text = taskProgress.Detail.Length > 0 ? taskProgress.Detail : "正在本机处理，请稍候";
        taskBar!.IsIndeterminate = taskProgress.Fraction == null;
        taskBar.Value = Math.Clamp(taskProgress.Fraction ?? 0, 0, 1) * 100;
        taskPercent!.Text = taskProgress.Fraction is { } n ? $"{n:P0} · 当前阶段" : "处理中";
    }
    void Records()
    {
        Head("任务记录", "查看当前处理阶段、排队文件与导出结果。");
        var summary = new DockPanel();
        if (history.Count > 0) {
            var clear = B("清空历史", () => { history.Clear(); Save(); Home(5); });
            DockPanel.SetDock(clear, Dock.Right); summary.Children.Add(clear);
        }
        summary.Children.Add(T($"{(current == null ? 0 : 1)} 正在处理    ·    {queue.Count} 等待    ·    {history.Count(e => e.State == "已完成")} 已完成    ·    {history.Count(e => e.State == "失败")} 失败", 13, "#ABB6CF"));
        Add(summary, 23);
        if (current != null) {
            var panel = new StackPanel();
            var top = new DockPanel();
            taskElapsed = T("", 13, "#ABB6CF"); DockPanel.SetDock(taskElapsed, Dock.Right); top.Children.Add(taskElapsed);
            top.Children.Add(T("●  正在处理   ·   " + labels[current.Tool] + (current.QwenPython != null ? " / Qwen" : ""), 13, "#AFC3FF", true));
            panel.Children.Add(top);
            var file = T(Path.GetFileName(current.File), 17, bold: true); file.ToolTip = current.File; Push(panel, file, 16);
            var stageLine = new DockPanel(); taskPercent = T("", 12, "#AFC3FF"); DockPanel.SetDock(taskPercent, Dock.Right); stageLine.Children.Add(taskPercent);
            taskStage = T("", 14); stageLine.Children.Add(taskStage); Push(panel, stageLine, 20);
            taskBar = new ProgressBar { Height = 6, Minimum = 0, Maximum = 100, Foreground = C("#8FAAFF"), Background = C("#2B3448"), BorderThickness = new(0) }; Push(panel, taskBar, 10);
            taskDetail = T("", 12, "#AAB7D2"); Push(panel, taskDetail, 12);
            Add(TaskSurface(panel, true), 16);
            RefreshTaskProgress();
            timer.Tick += (_, _) => RefreshTaskProgress(); timer.Interval = TimeSpan.FromSeconds(1); timer.Start();
        }
        if (queue.Count > 0) {
            Add(T("等待处理", 16, bold: true), 25);
            int index = 0;
            foreach (var job in queue) {
                var p = new StackPanel(); p.Children.Add(T($"{++index:00}   {Path.GetFileName(job.File)}", 14));
                Push(p, T(labels[job.Tool] + (job.QwenPython != null ? " / Qwen" : "") + "   ·   等待前面的任务完成", 12, "#A5AEC4"), 6);
                Add(TaskSurface(p), 8);
            }
        }
        if (history.Count > 0) Add(T("历史记录", 16, bold: true), 27);
        foreach (var entry in history) {
            var panel = new StackPanel();
            panel.Children.Add(T((entry.State == "已完成" ? "✓  " : "!  ") + entry.State + (entry.Seconds is { } sec ? "   ·   耗时 " + Elapsed(sec) : ""), 12, entry.State == "失败" ? "#FFAB99" : "#81DCC2"));
            var title = T(entry.Name, 14); title.ToolTip = entry.Name; Push(panel, title, 9);
            Push(panel, T(entry.Result.Split('\n')[0], 12, "#A5AEC4"), 6);
            var b = B(panel, () => { if (entry.State == "已完成") Open(Path.GetDirectoryName(entry.Result)!); else Note(entry.Result); }, "#191C25", 18);
            b.ToolTip = entry.State == "已完成" ? "打开输出文件夹\n" + entry.Result : entry.Result;
            Add(b, 9);
        }
        if (current == null && queue.Count == 0 && history.Count == 0) {
            var p = new StackPanel(); p.Children.Add(T("还没有任务", 18, bold: true));
            Push(p, T("选择一个工具开始处理，进度和结果会显示在这里。", 13, "#ABB6CF"), 8);
            Push(p, B("浏览工具", () => Home(0)), 20); Add(TaskSurface(p), 24);
        }
    }
}
