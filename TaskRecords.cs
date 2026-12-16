using System.Windows;
using System.Windows.Controls;
partial class Box
{
    readonly Stopwatch taskWatch = new();
    TaskProgress taskProgress = new("准备文件");
    TextBlock? taskStage, taskElapsed, taskDetail, taskPercent;
    ProgressBar? taskBar;
    static string Elapsed(double seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(seconds >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss");
    Border TaskSurface(UIElement child, bool active = false) => new()
    {
        Child = child, Padding = new(20), Background = C(active ? Palette.Panel : Palette.Paper),
        BorderBrush = C(active ? Palette.Focus : Palette.Outline), BorderThickness = new(1), CornerRadius = new(12)
    };
    static ProgressBar TaskMeter() => new()
    {
        Height = 6, Minimum = 0, Maximum = 100, Foreground = C(Palette.Accent),
        Background = C(Palette.Outline), BorderThickness = new(0)
    };
    void SetTaskMeter(ProgressBar bar)
    {
        bar.IsIndeterminate = taskProgress.Fraction == null;
        bar.Value = Math.Clamp(taskProgress.Fraction ?? 0, 0, 1) * 100;
    }
    static void Push(StackPanel panel, FrameworkElement item, int top = 10) { item.Margin = new(0, top, 0, 0); panel.Children.Add(item); }
    void RefreshTaskProgress()
    {
        if (screen == 0) refreshRecentProgress?.Invoke();
        if (screen != 5 || current == null || taskStage == null) return;
        taskStage.Text = taskProgress.Stage;
        taskElapsed!.Text = "已用时  " + Elapsed(taskWatch.Elapsed.TotalSeconds);
        taskDetail!.Text = taskProgress.Detail.Length > 0 ? taskProgress.Detail : "正在本机处理，请稍候";
        SetTaskMeter(taskBar!);
        taskPercent!.Text = taskProgress.Fraction is { } n ? $"{n:P0} · 当前阶段" : "处理中";
    }
    void Records()
    {
        Head("任务记录", "查看当前处理阶段、排队文件与导出结果。");
        var summary = new DockPanel();
        if (history.Count > 0) {
            var clear = B("清空历史", ClearHistory, "Danger");
            DockPanel.SetDock(clear, Dock.Right); summary.Children.Add(clear);
        }
        summary.Children.Add(T($"{(current == null ? 0 : 1)} 正在处理    ·    {queue.Count} 等待    ·    {history.Count(e => e.State == "已完成")} 已完成    ·    {history.Count(e => e.State == "失败")} 失败    ·    {history.Count(e => e.State == "已取消")} 已取消", 13, Palette.Muted));
        Add(summary, 23);
        ShowHistoryNotice();
        if (current != null) {
            var panel = new StackPanel();
            var top = new DockPanel();
            if (currentStop != null)
            {
                var cancel = B("取消当前任务", CancelCurrent, "Danger");
                cancel.IsEnabled = !currentStop.IsCancellationRequested;
                cancel.Margin = new(15, 0, 0, 0);
                DockPanel.SetDock(cancel, Dock.Right);
                top.Children.Add(cancel);
            }
            taskElapsed = T("", 13, Palette.Muted); DockPanel.SetDock(taskElapsed, Dock.Right); top.Children.Add(taskElapsed);
            top.Children.Add(T("●  正在处理   ·   " + labels[current.Tool] + (current.QwenPython != null ? " / Qwen" : ""), 13, Palette.Accent, true));
            panel.Children.Add(top);
            var file = T(Path.GetFileName(current.File), 17, bold: true); file.ToolTip = current.File; Push(panel, file, 16);
            var stageLine = new DockPanel(); taskPercent = T("", 12, Palette.Accent); DockPanel.SetDock(taskPercent, Dock.Right); stageLine.Children.Add(taskPercent);
            taskStage = T("", 14); stageLine.Children.Add(taskStage); Push(panel, stageLine, 20);
            taskBar = TaskMeter(); Push(panel, taskBar, 10);
            taskDetail = T("", 12, Palette.Muted); Push(panel, taskDetail, 12);
            Add(TaskSurface(panel, true), 16);
            RefreshTaskProgress();
            timer.Tick += (_, _) => RefreshTaskProgress(); timer.Interval = TimeSpan.FromSeconds(1); timer.Start();
        }
        if (queue.Count > 0) {
            Add(T("等待处理", 16, bold: true), 25);
            int index = 0;
            foreach (var job in queue) {
                var p = new StackPanel(); p.Children.Add(T($"{++index:00}   {Path.GetFileName(job.File)}", 14));
                Push(p, T(labels[job.Tool] + (job.QwenPython != null ? " / Qwen" : "") + "   ·   等待前面的任务完成", 12, Palette.Muted), 6);
                var remove = B("移除", () => RemoveWaiting(job));
                remove.ToolTip = "移出等待队列，保留源文件";
                remove.Margin = new(14, 0, 0, 0);
                DockPanel.SetDock(remove, Dock.Right);
                Add(TaskSurface(new DockPanel { Children = { remove, p } }), 8);
            }
        }
        if (history.Count > 0) Add(T("历史记录", 16, bold: true), 27);
        foreach (var entry in history) {
            var panel = new StackPanel();
            var color = entry.State switch { "已完成" => Palette.Positive, "失败" => Palette.Negative, _ => Palette.Muted };
            panel.Children.Add(T(entry.State + (entry.Seconds is { } sec ? "   ·   耗时 " + Elapsed(sec) : ""), 12, color));
            var title = T(entry.Name, 14); title.ToolTip = entry.Name; Push(panel, title, 9);
            Push(panel, T(entry.Result.Split('\n')[0], 12, Palette.Muted), 6);
            var b = B(panel, () => { if (entry.State == "已完成") OpenTaskFolder(Path.GetDirectoryName(entry.Result)); else Note(entry.Result); }, Palette.Panel, 18);
            b.BorderBrush = C(Palette.Outline);
            b.ToolTip = entry.State == "已完成" ? "打开输出文件夹\n" + entry.Result : entry.Result;
            Add(b, 9);
        }
        if (current == null && queue.Count == 0 && history.Count == 0) {
            var p = new StackPanel(); p.Children.Add(T("还没有任务", 18, bold: true));
            Push(p, T("选择一个工具开始处理，进度和结果会显示在这里。", 13, Palette.Muted), 8);
            Push(p, B("浏览工具", () => Home(CatalogScreen), "Primary"), 20); Add(TaskSurface(p), 24);
        }
    }
}
