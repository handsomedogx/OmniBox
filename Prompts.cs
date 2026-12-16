using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class Box
{
    sealed record Prompt(string Title, string Body);

    void PromptPage()
    {
        rebuildView = () => Tool(23, null);
        Add(ToolHeading(23, "仅保存在本机，按最近编辑时间排列。"), 0);
        var path = Path.Combine(store, "prompts.json");
        string? Read()
        {
            try { return File.ReadAllText(path); }
            catch (FileNotFoundException) { return null; }
        }
        string? snapshot;
        List<Prompt> items;
        try
        {
            snapshot = Read();
            items = snapshot == null ? [] : JsonSerializer.Deserialize<List<Prompt>>(snapshot) ?? throw new JsonException();
            if (items.Any(p => p?.Title == null || p.Body == null)) throw new JsonException();
        }
        catch (Exception ex)
        {
            Add(T("无法读取提示词，原文件已保留。请检查 prompts.json。", 14, Palette.Negative));
            Add(T(ex.Message, 12));
            Add(B("打开数据目录", () => Open(store)));
            return;
        }

        var search = Field();
        System.Windows.Automation.AutomationProperties.SetHelpText(search, "搜索标题或正文");
        search.Width = double.NaN;
        var summary = T("", 13, Palette.Muted);
        var list = new ListBox();
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        list.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var detail = T("正文", 16, bold: true);
        var content = Area(340);
        content.IsReadOnly = true;
        var actions = Row();
        search.Padding = new(10, 7, 10, 7);
        var bar = new DockPanel();
        var create = B("＋ 新建提示词", () => EditPrompt(null), "Primary");
        create.Margin = new(12, 0, 0, 0);
        DockPanel.SetDock(create, Dock.Right);
        bar.Children.Add(create);
        bar.Children.Add(search);
        System.Windows.Automation.AutomationProperties.SetName(search, "搜索提示词");
        var left = new StackPanel { Children = { bar } };
        var right = new StackPanel { Children = { detail } };
        Place(left, summary);
        Place(left, list, 8);
        Place(right, content);
        Place(right, actions);
        Add(SideBySide(UsagePanel(left), UsagePanel(right), .43), 20);
        TrackSize(list, () =>
        {
            list.Height = Math.Clamp(ActualHeight - 295, 260, 1000);
            content.Height = list.Height - 8;
        });
        list.SelectionChanged += (_, _) =>
        {
            actions.Children.Clear();
            if (list.SelectedItem is not ListBoxItem { Tag: Prompt item })
            {
                content.Clear();
                detail.Text = "正文";
                return;
            }
            detail.Text = item.Title;
            content.Text = item.Body;
            content.ScrollToHome();
            actions.Children.Add(Row(B("复制", () =>
            {
                try { Clipboard.SetText(item.Body); summary.Text = "已复制正文 · " + item.Title; }
                catch (Exception ex) { Note(ex.Message); }
            }, "Primary"), B("编辑", () => EditPrompt(item)), B("删除", () =>
            {
                if (MessageBox.Show(this, $"删除「{item.Title}」？", "提示词管理", MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes &&
                    Save(items.Where(p => !ReferenceEquals(p, item)).ToList())) Render();
            }, "Danger")));
        };
        search.TextChanged += (_, _) => Render();
        shortcut = e =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
            {
                search.Focus();
                search.SelectAll();
                e.Handled = true;
            }
        };

        bool Save(List<Prompt> next)
        {
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using var guard = new FileStream(path + ".lock", FileMode.Create, FileAccess.Write,
                    FileShare.None, 1, FileOptions.DeleteOnClose);
                if (Read() != snapshot) throw new IOException("提示词文件已更新，请重新打开提示词管理后再修改。");
                var json = JsonSerializer.Serialize(next, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(temp, json);
                File.Move(temp, path, true);
                snapshot = json;
                items = next;
                return true;
            }
            catch (Exception ex)
            {
                Note("保存失败。" + ex.Message);
                return false;
            }
            finally
            {
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        void EditPrompt(Prompt? original)
        {
            var panel = new DockPanel { Margin = new(22) };
            var dialog = new Window
            {
                Owner = this, Title = original == null ? "新建提示词" : "编辑提示词",
                Width = 600, Height = 510, MinWidth = 400, MinHeight = 340,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = C(Palette.Paper), FontFamily = FontFamily, FontSize = FontSize, Content = panel
            };
            var title = Field(original?.Title ?? "");
            title.Width = double.NaN;
            title.Padding = new(10, 7, 10, 7);
            title.Margin = new(0, 6, 0, 16);
            var body = Area(200);
            body.Height = double.NaN;
            body.Text = original?.Body ?? "";
            body.Margin = new(0, 6, 0, 16);
            var initialBody = body.Text;
            bool saved = false;
            void Commit()
            {
                if (string.IsNullOrWhiteSpace(title.Text)) { Note("请输入标题。"); title.Focus(); return; }
                if (string.IsNullOrWhiteSpace(body.Text)) { Note("请输入提示词正文。"); body.Focus(); return; }
                if (!Save([new(title.Text.Trim(), body.Text), .. items.Where(p => !ReferenceEquals(p, original))])) return;
                saved = true;
                dialog.Close();
                search.Clear();
                Render();
                scroll.ScrollToTop();
            }
            var buttons = Row(B("取消", dialog.Close), B("保存", Commit, "Primary"));
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(buttons, Dock.Bottom);
            panel.Children.Add(buttons);
            foreach (FrameworkElement control in new FrameworkElement[] { T("标题"), title, T("正文") })
            {
                DockPanel.SetDock(control, Dock.Top);
                panel.Children.Add(control);
            }
            panel.Children.Add(body);
            dialog.Loaded += (_, _) => title.Focus();
            dialog.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Commit(); }
                else if (e.Key == Key.Escape) dialog.Close();
            };
            dialog.Closing += (_, e) =>
            {
                if (!saved && (title.Text != (original?.Title ?? "") || body.Text != initialBody))
                    e.Cancel = MessageBox.Show(dialog, "放弃未保存的修改？", "提示词管理", MessageBoxButton.YesNo,
                        MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes;
            };
            dialog.ShowDialog();
        }

        void Render()
        {
            list.Items.Clear();
            var query = search.Text.Trim();
            foreach (var item in items)
            {
                if (!item.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !item.Body.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                var text = new StackPanel();
                text.Children.Add(T(item.Title, 15, bold: true));
                var preview = T(item.Body.ReplaceLineEndings(" "), 13, Palette.Muted);
                preview.Margin = new(0, 6, 0, 0);
                text.Children.Add(preview);
                list.Items.Add(new ListBoxItem { Tag = item, Content = text, Padding = new(10, 9, 10, 9) });
            }
            if (list.Items.Count > 0) { list.SelectedIndex = 0; list.ScrollIntoView(list.SelectedItem); }
            summary.Text = items.Count == 0 ? "还没有提示词，点击「新建提示词」添加第一条。" :
                query.Length == 0 ? $"共 {items.Count} 条" : $"找到 {list.Items.Count} 条，共 {items.Count} 条";
        }
        Render();
    }
}
