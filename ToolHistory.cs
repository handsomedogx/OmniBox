using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

partial class Box
{
    void HistoryHeader(int id, Action open, params Button[] commands)
    {
        var button = B(Row(Glyph("\uE81C", 16), T("历史记录")), open);
        button.Height = 40;
        System.Windows.Automation.AutomationProperties.SetName(button, "历史记录");
        var actions = Row([.. commands, button]);
        actions.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(actions, Dock.Right);
        var hint = id switch { 15 => JsonHint, 21 or CurrencyTool => null, _ => hints[id] };
        var header = new DockPanel { Children = { actions, ToolHeading(id, hint) } };
        page.Children.Insert(0, header);
    }

    sealed record ToolSnapshot(DateTimeOffset Time, string Action, string Input, string Extra = "", string Result = "", bool IgnoreSpaces = false, bool IgnoreCase = false)
    {
        public int Size => Input.Length + Extra.Length + Result.Length;
    }
    sealed record ToolLog(bool Paused, List<ToolSnapshot> Items);
    readonly Dictionary<int, string> toolLogWarnings = new();
    static string LogPath(int id) => Path.Combine(store, $"tool-{id}.dat");

    ToolLog ReadLog(int id)
    {
        var path = LogPath(id);
        if (!File.Exists(path)) return new(false, []);
        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        return JsonSerializer.Deserialize<ToolLog>(bytes) ?? throw new InvalidDataException();
    }

    void WriteLog(int id, ToolLog log)
    {
        var path = LogPath(id);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(log), null, DataProtectionScope.CurrentUser));
            File.Move(temp, path, true);
            toolLogWarnings.Remove(id);
        }
        finally { File.Delete(temp); }
    }

    void RememberTool(int id, ToolSnapshot entry, DateTimeOffset? previousEdit = null)
    {
        if (entry.Input.Length + entry.Extra.Length == 0) return;
        try
        {
            var log = ReadLog(id);
            if (log.Paused) return;
            if (entry.Size > 131072)
            {
                toolLogWarnings[id] = "最近一次内容超过 131,072 个字符，未记录。";
                return;
            }
            var items = log.Items;
            if (items.Count > 0 && items[0].Time == previousEdit && entry.Time - items[0].Time < TimeSpan.FromSeconds(8))
                items.RemoveAt(0);
            items.RemoveAll(old => (old with { Time = entry.Time }) == entry);
            items.Insert(0, entry);
            while (items.Count > 20 || items.Sum(x => x.Size) > 524288) items.RemoveAt(items.Count - 1);
            WriteLog(id, log);
        }
        catch (Exception e) { toolLogWarnings[id] = "历史记录未保存 · " + e.Message; }
    }

    void ShowToolLog(int id, Action<ToolSnapshot> restore)
    {
        ToolLog log;
        try { log = ReadLog(id); }
        catch (Exception e) { Note("无法读取历史记录 · " + e.Message); return; }
        var body = new DockPanel();
        var dialog = PickerWindow(labels[id] + " · 历史记录", 660, 580, body);
        var list = new StackPanel();
        var statusLine = T("", 12, Palette.Muted);
        var pause = new CheckBox { Content = "暂停记录", IsChecked = log.Paused, VerticalAlignment = VerticalAlignment.Center };
        void Save(ToolLog next)
        {
            try { WriteLog(id, next); log = next; Render(); }
            catch (Exception e) { pause.IsChecked = log.Paused; Note("历史记录未更新 · " + e.Message); }
        }
        Button clear = null!;
        clear = B("清空历史", () =>
        {
            if (MessageBox.Show(dialog, $"清空「{labels[id]}」的全部历史记录？", "清空历史", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) Save(log with { Items = [] });
        }, "Transparent", 7);
        pause.Click += (_, _) => Save(log with { Paused = pause.IsChecked == true });
        var footer = new DockPanel { Margin = new(0, 12, 0, 0) };
        var controls = Row(pause, clear);
        DockPanel.SetDock(controls, Dock.Right);
        footer.Children.Add(controls);
        footer.Children.Add(statusLine);
        DockPanel.SetDock(footer, Dock.Bottom);
        body.Children.Add(footer);
        body.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        static string Preview(string s) => s[..Math.Min(80, s.Length)].Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
        void Render()
        {
            list.Children.Clear();
            clear.IsEnabled = log.Items.Count > 0;
            statusLine.Text = toolLogWarnings.GetValueOrDefault(id) ?? "本机加密保存 · 最多 20 条";
            statusLine.ToolTip = statusLine.Text;
            if (!clear.IsEnabled) list.Children.Add(T("暂无历史记录", 14, Palette.Muted));
            foreach (var entry in log.Items)
            {
                var row = new DockPanel { Margin = new(0, 4, 6, 4) };
                var buttons = Row(B(id == 19 ? "查看" : "回填", () => { dialog.Close(); restore(entry); }, Palette.Tint, 9),
                    B("删除", () => Save(log with { Items = log.Items.Where(x => x != entry).ToList() }), "Transparent", 7));
                DockPanel.SetDock(buttons, Dock.Right);
                row.Children.Add(buttons);
                var title = $"{entry.Time.LocalDateTime:yyyy-MM-dd HH:mm:ss}    {entry.Action}";
                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(T(title, 12, Palette.Muted));
                if (id == 18) info.Children.Add(T("表达式  " + Preview(entry.Extra), 13, Palette.Accent));
                info.Children.Add(T(id == CurrencyTool ? $"{entry.Input} {entry.Action[..3]} = {entry.Result} {entry.Action[^3..]}" : Preview(entry.Input)));
                if (id == CurrencyTool) info.Children.Add(T("汇率  " + entry.Extra, 13, Palette.Secondary));
                if (id == 21) info.Children.Add(T(Preview(entry.Extra), 14, Palette.Secondary));
                row.Children.Add(info);
                list.Children.Add(UsagePanel(row));
            }
        }
        Render();
        dialog.ShowDialog();
    }
}
