using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

partial class Box
{
    Window PickerWindow(string title, double width, double height, DockPanel body)
    {
        var dialog = new Window
        {
            Title = title, Owner = this, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = width, Height = Math.Min(ActualHeight - 12, height), WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, Background = Brushes.Transparent, AllowsTransparency = true,
            FontFamily = FontFamily, FontSize = 14, UseLayoutRounding = true,
            Content = new Border
            {
                Background = C(Palette.Paper), CornerRadius = new(18), Margin = new(20), Padding = new(24, 19, 24, 20),
                BorderBrush = C(Palette.Outline), BorderThickness = new(1), Child = body,
                Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 3, Opacity = .17 }
            }
        };
        var close = B(Glyph("\uE8BB", 14), dialog.Close, "Transparent");
        close.Padding = new(8);
        AutomationProperties.SetName(close, "关闭");
        DockPanel.SetDock(close, Dock.Right);
        var top = new DockPanel { Margin = new(0, 0, 0, 14), Children = { close, T(title, 21, bold: true) } };
        DockPanel.SetDock(top, Dock.Top);
        body.Children.Add(top);
        dialog.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); } };
        return dialog;
    }

    static IEnumerable<int> MatchingTools(string query)
    {
        query = query.Trim();
        if (query.Length == 0) return Favorites().Concat(groups[0]).Distinct();
        bool Matches(string s) => s.Contains(query, StringComparison.OrdinalIgnoreCase);
        return groups[0].Where(i => Matches(labels[i]) || Matches(hints[i]))
            .OrderByDescending(i => Matches(labels[i]));
    }

    void SearchTools()
    {
        var body = new DockPanel();
        var dialog = PickerWindow("搜索工具", 586, 548, body);
        var query = Field();
        query.Width = double.NaN;
        AutomationProperties.SetName(query, "搜索工具");
        AutomationProperties.SetHelpText(query, "输入工具名称、功能或格式");
        query.Margin = new(0, 0, 0, 10);
        DockPanel.SetDock(query, Dock.Top);
        body.Children.Add(query);
        var results = new StackPanel();
        body.Children.Add(new ScrollViewer { Content = results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        int index = 0;
        int? choice = null;
        var options = new List<Button>();
        void Highlight(int next)
        {
            if (options.Count == 0) return;
            options[index].Background = C(Palette.Paper);
            index = Math.Clamp(next, 0, options.Count - 1);
            options[index].Background = C(Palette.Tint);
            options[index].BringIntoView();
        }
        void Filter()
        {
            results.Children.Clear();
            options.Clear();
            index = 0;
            foreach (var id in MatchingTools(query.Text))
            {
                var row = Row(ToolImage(id, 32), T(labels[id], 14, bold: true), T(hints[id], 12, Palette.Muted));
                var button = B(row, () => { choice = id; dialog.Close(); }, "Transparent");
                button.Padding = new(10, 7, 10, 7);
                button.Focusable = false;
                AutomationProperties.SetName(button, labels[id]);
                options.Add(button);
                results.Children.Add(button);
            }
            if (options.Count == 0)
                results.Children.Add(T("没有匹配的工具，试试其他关键词", 14, Palette.Muted));
            Highlight(0);
        }
        query.TextChanged += (_, _) => Filter();
        query.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Up or Key.Down or Key.Enter) || options.Count == 0) return;
            e.Handled = true;
            if (e.Key == Key.Enter) options[index].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else Highlight(index + (e.Key == Key.Up ? -1 : 1));
        };
        dialog.Loaded += (_, _) => { Filter(); query.Focus(); };
        dialog.ShowDialog();
        if (choice is int selected) OpenTool(selected);
    }

    void CustomizeTools()
    {
        var selected = Favorites().ToList();
        var body = new DockPanel();
        var dialog = PickerWindow("自定义常用工具", 674, 665, body);
        var counter = T("", 13, Palette.Muted);
        counter.Margin = new(0, 0, 0, 12);
        DockPanel.SetDock(counter, Dock.Top);
        body.Children.Add(counter);
        var list = new StackPanel();
        var save = B("保存", () =>
        {
            try
            {
                File.WriteAllText(FavoritesPath, JsonSerializer.Serialize(selected));
                dialog.DialogResult = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Note(e.Message); }
        }, "Primary", 23);
        void Render()
        {
            list.Children.Clear();
            var instruction = selected.Count == DefaultTools.Length ? "取消勾选后可添加其他工具" : "勾选要显示的工具";
            counter.Text = $"已选 {selected.Count} / {DefaultTools.Length}    ·    {instruction}，用右侧箭头调整顺序";
            save.IsEnabled = selected.Count > 0;
            foreach (var id in selected.Concat(groups[0].Except(selected)))
            {
                int pos = selected.IndexOf(id);
                var check = new CheckBox
                {
                    Content = Row(ToolImage(id, 31), T(labels[id], 14, bold: true), T(hints[id], 12, Palette.Muted)),
                    IsChecked = pos >= 0, VerticalAlignment = VerticalAlignment.Center,
                    IsEnabled = pos >= 0 || selected.Count < DefaultTools.Length
                };
                AutomationProperties.SetName(check, labels[id]);
                check.Click += (_, _) =>
                {
                    if (check.IsChecked == true) selected.Add(id);
                    else selected.Remove(id);
                    Render();
                };
                var row = new DockPanel { Height = 46 };
                if (pos >= 0)
                {
                    Button Move(int offset)
                    {
                        var target = pos + offset;
                        var b = B(Glyph(offset < 0 ? "\uE74A" : "\uE74B", 14), () =>
                        {
                            (selected[pos], selected[target]) = (selected[target], selected[pos]);
                            Render();
                        }, "Transparent", 7);
                        b.IsEnabled = target >= 0 && target < selected.Count;
                        b.ToolTip = offset < 0 ? "上移" : "下移";
                        AutomationProperties.SetName(b, b.ToolTip + labels[id]);
                        return b;
                    }
                    var actions = Row(Move(-1), Move(1));
                    actions.Margin = new(0, 0, 16, 0);
                    DockPanel.SetDock(actions, Dock.Right);
                    row.Children.Add(actions);
                }
                row.Children.Add(check);
                list.Children.Add(row);
            }
        }
        var buttons = Row(B("取消", dialog.Close), save);
        DockPanel.SetDock(buttons, Dock.Right);
        var reset = B("恢复默认", () => { selected = DefaultTools.ToList(); Render(); }, "Transparent");
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        var footer = new DockPanel { Margin = new(0, 14, 0, 0), Children = { buttons, reset } };
        DockPanel.SetDock(footer, Dock.Bottom);
        body.Children.Add(footer);
        body.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Render();
        if (dialog.ShowDialog() == true) Home(0);
    }
}
