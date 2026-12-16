using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

partial class Box
{
    Action? refreshRecentTasks, refreshRecentProgress;
    record RecentTask(string FileName, string Tool, string State, string Time, string Detail, string? Folder);

    IEnumerable<RecentTask> RecentItems()
    {
        RecentTask Pending(Job job, string state, string started) =>
            new(Path.GetFileName(job.File), labels[job.Tool], state, started, job.File, job.Dir);
        if (current != null) yield return Pending(current, "处理中", (DateTime.Now - taskWatch.Elapsed).ToString("MM-dd HH:mm"));
        foreach (var job in queue) yield return Pending(job, "等待中", "—");
        foreach (var entry in history)
        {
            if (entry?.Name == null || entry.State == null || entry.Result == null) continue;
            // Existing tasks.json stores the start time, tool and input name as one label.
            // Split only at the first separator so even a filename containing · survives.
            var parts = entry.Name.Split("   ·   ", 2);
            var title = parts[0].Split("   ", 2);
            var time = title.Length == 2 ? title[0] : "";
            yield return new(parts[^1], parts.Length == 2 ? title[^1] : "—", entry.State, time,
                entry.Result, entry.State == "已完成" ? Path.GetDirectoryName(entry.Result) : null);
        }
    }

    void AddRecentTasks()
    {
        var header = new DockPanel();
        var link = B(Row(T("查看全部", 14, Palette.Accent), Glyph("\uE76C", 12, Palette.Accent)), () => Home(5), "Transparent");
        link.Padding = new(7, 4, 2, 4);
        AutomationProperties.SetName(link, "查看全部任务");
        DockPanel.SetDock(link, Dock.Right);
        header.Children.Add(link);
        header.Children.Add(T("最近任务", 22, bold: true));
        Add(header, 32);

        var rows = new StackPanel();
        Add(new Border { Child = rows, BorderBrush = C(Palette.Outline), BorderThickness = new(0, 1, 0, 0) }, 14);
        void Render()
        {
            rows.Children.Clear();
            refreshRecentProgress = null;
            foreach (var item in RecentItems().Take(3))
                rows.Children.Add(RecentRow(item));
            if (rows.Children.Count == 0)
            {
                var empty = Row(Glyph("\uE81C", 21, Palette.Muted), T("暂无任务，处理文件后可在这里查看进度和结果", 14, Palette.Muted));
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Height = 88;
                rows.Children.Add(empty);
            }
        }
        refreshRecentTasks = Render;
        leaveView += () => refreshRecentTasks = refreshRecentProgress = null;
        Render();
    }

    static Border TaskIcon(string fileName)
    {
        string ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        var asset = ext switch
        {
            "pdf" => 5,
            _ when Allowed(0).Contains(ext) => 11,
            _ when Allowed(1).Contains(ext) => 2,
            _ when Allowed(3).Contains(ext) => 3,
            _ => -1
        };
        if (asset >= 0) return new Border { Width = 42, Child = ToolImage(asset, 36) };
        var glyph = Allowed(5).Contains(ext) ? T("W", 17, "OnPrimary", true) : Glyph("\uE8A5", 17, "OnPrimary");
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new Border
        {
            Width = 29, Height = 29, CornerRadius = new(6), Child = glyph,
            Background = new LinearGradientBrush(Color.FromRgb(84, 157, 255), Color.FromRgb(12, 58, 194), 65)
        };
        return new Border { Width = 42, Child = badge };
    }

    FrameworkElement RecentRow(RecentTask item)
    {
        var grid = new Grid { Height = 53 };
        void Cell(FrameworkElement element, double weight, double min = 0)
        {
            Grid.SetColumn(element, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new() { Width = weight == 0 ? GridLength.Auto : new GridLength(weight, GridUnitType.Star), MinWidth = min });
            grid.Children.Add(element);
        }
        var name = new DockPanel { Margin = new(6, 0, 20, 0), ToolTip = item.FileName };
        name.Children.Add(TaskIcon(item.FileName));
        var label = T(item.FileName, 14, bold: true);
        label.Margin = new(12, 0, 0, 0);
        name.Children.Add(label);
        Cell(name, 32);
        var tool = T(item.Tool);
        tool.Margin = new(0, 0, 12, 0);
        tool.ToolTip = item.Tool;
        Cell(tool, 18);
        Cell(RecentState(item), 26, 152);
        var time = T(item.Time, 13, Palette.Secondary);
        Cell(time, 16, 96);
        Cell(TaskActions(item), 0);
        return new Border { Child = grid, BorderBrush = C(Palette.Outline), BorderThickness = new(0, 0, 0, 1) };
    }

    FrameworkElement RecentState(RecentTask item)
    {
        if (item.State == "处理中")
        {
            var panel = new DockPanel { Margin = new(0, 0, 24, 0) };
            var number = T("", 13);
            number.Margin = new(10, 0, 0, 0);
            DockPanel.SetDock(number, Dock.Right);
            panel.Children.Add(number);
            var meter = TaskMeter();
            panel.Children.Add(meter);
            refreshRecentProgress = () =>
            {
                SetTaskMeter(meter);
                number.Text = taskProgress.Fraction == null ? item.State : $"{meter.Value:0}%";
                panel.ToolTip = (taskProgress.Stage + "\n" + taskProgress.Detail).TrimEnd();
            };
            refreshRecentProgress();
            return panel;
        }
        var (glyph, color) = item.State switch
        {
            "已完成" => ("\uE930", Palette.Positive),
            "失败" => ("\uE783", Palette.Negative),
            "已取消" => ("\uE711", Palette.Muted),
            _ => ("\uE823", Palette.Muted)
        };
        var state = Row(Glyph(glyph, 16, color), T(item.State));
        state.ToolTip = item.Detail;
        return state;
    }

    static void OpenTaskFolder(string? folder)
    {
        if (Directory.Exists(folder)) Open(folder);
        else Note("找不到输出文件夹，请检查保存位置。");
    }

    FrameworkElement TaskActions(RecentTask item)
    {
        Button ActionIcon(string glyph, string hint, Action click)
        {
            var button = B(Glyph(glyph, 17, Palette.Text), click, "Transparent");
            button.Width = button.Height = 34;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.Padding = new(0);
            button.ToolTip = hint;
            AutomationProperties.SetName(button, hint + " · " + item.FileName);
            return button;
        }
        bool noOutput = item.State is "失败" or "已取消";
        var action = noOutput
            ? ActionIcon("\uE946", "查看详情", () => Note(item.Detail))
            : ActionIcon("\uE8B7", "打开输出文件夹", () => OpenTaskFolder(item.Folder));
        var menu = new ContextMenu { Placement = PlacementMode.Bottom };
        void Option(string title, Action command)
        {
            var option = new MenuItem { Header = title };
            option.Click += (_, _) => command();
            menu.Items.Add(option);
        }
        Option(noOutput ? "复制详情" : item.State == "已完成" ? "复制输出路径" : "复制源文件路径", () =>
        {
            try { Clipboard.SetText(item.Detail); } catch (Exception ex) { Note(ex.Message); }
        });
        Option("查看任务记录", () => Home(5));
        var more = ActionIcon("\uE712", "更多操作", () => menu.IsOpen = true);
        menu.PlacementTarget = more;
        return Row(action, more);
    }
}
