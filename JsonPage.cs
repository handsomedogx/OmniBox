using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Highlighting;

partial class Box
{
    sealed class SyntaxBrush(string key) : HighlightingBrush
    {
        public override Brush GetBrush(ICSharpCode.AvalonEdit.Rendering.ITextRunConstructionContext context) =>
            C(key).CloneCurrentValue();
    }

    sealed class JsonSyntax(HighlightingRuleSet rule) : IHighlightingDefinition
    {
        public string Name => "JSON";
        public HighlightingRuleSet MainRuleSet => rule;
        public HighlightingRuleSet GetNamedRuleSet(string name) => rule;
        public HighlightingColor GetNamedColor(string name) => null!;
        public IEnumerable<HighlightingColor> NamedHighlightingColors => [];
        public IDictionary<string, string> Properties { get; } = new Dictionary<string, string>();
    }
    const string JsonDemo = """{"应用":"OmniBox","本地运行":true,"设置":{"缩进":2,"语言":"中文"},"片段":[{"开始":1.5,"结束":3},{"开始":4,"结束":6}],"备注":null}""";
    static JsonSerializerOptions JsonOptions(int spaces = 0) => new() { WriteIndented = spaces > 0, IndentSize = spaces, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static string JsonTransform(string action, string s, int spaces)
    {
        string value = s.Trim();
        switch (action)
        {
            case "添加转义": return JsonSerializer.Serialize(s, JsonOptions());
            case "去除转义":
                if (value.StartsWith('"') && value.EndsWith('"')) return JsonSerializer.Deserialize<string>(value)!;
                return JsonSerializer.Deserialize<string>("\"" + s + "\"")!;
            case "中文转 Unicode": return Regex.Replace(s, @"[^\u0000-\u007f]", m => @"\u" + ((int)m.Value[0]).ToString("x4"));
            case "Unicode 转中文":
                return Regex.Replace(s, @"\\\\|\\u([0-9a-fA-F]{4})", m =>
                {
                    if (!m.Groups[1].Success) return m.Value;
                    char c = (char)Convert.ToInt32(m.Groups[1].Value, 16);
                    return c < 128 ? m.Value : c.ToString();
                });
            case "转查询参数":
                var obj = JsonNode.Parse(s) as JsonObject ?? throw new Exception("请使用 JSON 对象");
                return string.Join("&", obj.Select(k => Uri.EscapeDataString(k.Key) + "=" + Uri.EscapeDataString(k.Value?.ToString() ?? "null")));
            default:
                using (var doc = JsonDocument.Parse(s)) return JsonSerializer.Serialize(doc.RootElement, JsonOptions(action == "格式化" ? spaces : 0));
        }
    }
    Action<string> copyJson = Clipboard.SetText;
    Func<string> pasteJson = () => Clipboard.ContainsText() ? Clipboard.GetText() : throw new Exception("剪贴板里没有文本");
    Action<string>? jsonImport;
    readonly Lazy<ICSharpCode.AvalonEdit.Document.TextDocument> jsonDocument = new();
    string jsonDraft { get => jsonDocument.Value.Text; set => jsonDocument.Value.Text = value; }
    Func<string?> chooseJsonSaveFile = () =>
    {
        var dialog = new SaveFileDialog { Filter = "JSON|*.json|文本|*.txt", FileName = "data.json" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    };
    const string JsonHint = "点击 ＋ 添加子节点，双击修改。悬停可复制、粘贴或删除。";
    void JsonPage()
    {
        var edit = new TextEditor { ShowLineNumbers = true, WordWrap = true, Background = C(Palette.Panel), Foreground = C(Palette.Text), LineNumbersForeground = C(Palette.Muted), FontFamily = new("Consolas, Microsoft YaHei UI"), FontSize = 14, Padding = new(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        edit.Document = jsonDocument.Value;
        edit.TextArea.Caret.CaretBrush = edit.Foreground;
        var rule = new HighlightingRuleSet();
        void ColorRule(string pattern, string color) => rule.Rules.Add(new HighlightingRule { Regex = new Regex(pattern), Color = new HighlightingColor { Foreground = new SyntaxBrush(color) } });
        ColorRule(@"""(?:\\.|[^""\\])*""(?=\s*:)", Palette.Accent);
        ColorRule(@"""(?:\\.|[^""\\])*""", Palette.Positive);
        ColorRule(@"\b(true|false|null)\b|[-0-9.]+", Palette.Amber);
        edit.TextArea.TextView.LineTransformers.Add(new ICSharpCode.AvalonEdit.Highlighting.HighlightingColorizer(new JsonSyntax(rule)));
        var tree = new TreeView { Background = C(Palette.Panel), BorderThickness = new(0), Padding = new(6), Foreground = edit.Foreground };
        var note = T("", 12, Palette.Positive); var indent = Choice("2空格 4空格"); indent.MinWidth = 87;
        var font = Choice("14px 16px 18px 12px"); font.MinWidth = 78;
        int Spaces() => indent.SelectedIndex == 0 ? 2 : 4;
        var area = new Grid();
        area.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star), MinWidth = 210 });
        area.ColumnDefinitions.Add(new() { Width = new(8) });
        area.ColumnDefinitions.Add(new() { Width = new(1.1, GridUnitType.Star), MinWidth = 210 });
        var splitter = new GridSplitter { HorizontalAlignment = HorizontalAlignment.Stretch, Background = C(Palette.Subtle) };
        Grid.SetColumn(splitter, 1); Grid.SetColumn(tree, 2); area.Children.Add(edit); area.Children.Add(splitter); area.Children.Add(tree);
        var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        void Error(Exception ex)
        {
            note.Foreground = C(Palette.Negative); note.Text = ex is JsonException je ? $"第 {je.LineNumber + 1} 行，第 {je.BytePositionInLine + 1} 字节   {je.Message}" : ex.Message; note.ToolTip = note.Text;
        }
        void Replace(string s) { edit.Document.Replace(0, edit.Document.TextLength, s); edit.ScrollToHome(); edit.Focus(); }
        void Safe(Action action) { try { action(); } catch (Exception e) { Error(e); } }
        JsonNode? root = null;
        Action? commitDraft = null;
        Func<bool>? draftChanged = null;
        string originalText = edit.Text;
        bool Unsaved() => draftChanged?.Invoke() == true || edit.Text != originalText;
        editorChanges[screen] = Unsaved;
        void EndDraft()
        {
            commitDraft = null;
            draftChanged = null;
            edit.IsReadOnly = false;
        }
        void RequireNoDraft()
        {
            if (commitDraft != null) throw new InvalidOperationException("请先按 Enter 保存当前节点，或按 Esc 取消。");
        }
        var expandedPaths = new HashSet<string>();
        bool restoring = false;
        var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        empty.Children.Add(T("从空白结构开始", 15, Palette.Secondary, true));
        var emptyButtons = Row(B("新建对象", () => Replace("{}")), B("新建数组", () => Replace("[]")));
        emptyButtons.Margin = new(0, 12, 0, 15); empty.Children.Add(emptyButtons);
        var demo = B("示例", () => { if (edit.Document.TextLength == 0) Replace(JsonTransform("格式化", JsonDemo, Spaces())); }, "Transparent");
        demo.HorizontalAlignment = HorizontalAlignment.Left; demo.Foreground = C(Palette.Accent); empty.Children.Add(demo);
        Grid.SetColumn(empty, 2); area.Children.Add(empty);
        void SaveTree()
        {
            var json = root?.ToJsonString(JsonOptions(Spaces())) ?? "null";
            EndDraft();
            var offset = edit.VerticalOffset;
            restoring = true;
            try
            {
                edit.Document.Replace(0, edit.Document.TextLength, json);
                edit.ScrollToVerticalOffset(offset);
                Refresh();
            }
            finally { restoring = false; }
        }
        Button Small(string text, string title, Action action, string color = Palette.Secondary)
        {
            var b = B(text, () => Safe(action), "Transparent", 4);
            b.ToolTip = title; b.FontSize = 12; b.Padding = new(5, 2, 5, 2); b.Foreground = C(color); return b;
        }
        Grid Placeholder(TextBox input, string hint)
        {
            var g = new Grid(); g.Children.Add(input);
            var tip = T(hint, 12, Palette.Muted); tip.IsHitTestVisible = false; tip.Margin = new(9, 0, 0, 0); g.Children.Add(tip);
            void Show() => tip.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            input.TextChanged += (_, _) => Show(); Show(); return g;
        }
        void Modify(TreeViewItem host, JsonNode? parent, string key, JsonNode? node, bool add, bool focusKey = false, string? pasted = null)
        {
            RequireNoDraft();
            var row = host;
            if (add)
            {
                host.IsExpanded = true;
                row = new TreeViewItem();
                host.Items.Add(row);
                host.IsExpanded = true;
            }
            var previous = row.Header;
            var field = Field(add ? "" : key, 92);
            var body = Field(pasted ?? (add ? "" : node?.ToJsonString(JsonOptions()) ?? "null"), 144);
            body.ToolTip = "可输入 JSON 值或普通文字，数字字符串请加双引号";
            var editor = new StackPanel { Orientation = Orientation.Horizontal };
            if (parent is JsonObject) editor.Children.Add(Placeholder(field, "字段名"));
            else editor.Children.Add(T(parent is JsonArray arr ? (add ? arr.Count.ToString() : key) : "$", 13, Palette.Accent));
            var sep = T(" : ", 14, Palette.Muted); editor.Children.Add(sep);
            editor.Children.Add(Placeholder(body, "值或 JSON"));
            var original = note.Text;
            void Cancel()
            {
                EndDraft();
                if (add) host.Items.Remove(row); else row.Header = previous;
                note.Text = original; note.Foreground = C(Palette.Positive); note.ToolTip = null;
            }
            void Commit()
            {
                if (parent is JsonObject obj)
                {
                    if ((add || key != field.Text) && string.IsNullOrWhiteSpace(field.Text)) throw new Exception("请填写字段名");
                    if ((add || key != field.Text) && obj.ContainsKey(field.Text)) throw new Exception("字段名已存在，请换一个名称");
                }
                var raw = body.Text.Trim();
                JsonNode? value;
                try { value = JsonNode.Parse(raw); }
                catch (JsonException) when (!raw.StartsWith('{') && !raw.StartsWith('[') && !raw.StartsWith('"'))
                {
                    value = JsonValue.Create(body.Text);
                }
                if (parent is JsonObject o)
                {
                    if (add) o.Add(field.Text, value);
                    else if (field.Text == key) o[key] = value;
                    else { var i = o.IndexOf(key); o.RemoveAt(i); o.Insert(i, field.Text, value); }
                }
                else if (parent is JsonArray array)
                {
                    if (add) array.Add(value); else array[int.Parse(key)] = value;
                }
                else root = value;
                SaveTree();
            }
            editor.Children.Add(Small("✓", "保存 (Enter)", Commit, Palette.Positive));
            editor.Children.Add(Small("×", "取消 (Esc)", Cancel, Palette.Negative));
            editor.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Cancel(); }
                else if (e.Key == System.Windows.Input.Key.Enter)
                {
                    e.Handled = true;
                    if (add && field.IsKeyboardFocused && body.Text == "") body.Focus(); else Safe(Commit);
                }
            };
            row.Header = editor;
            string initialKey = field.Text, initialValue = body.Text;
            draftChanged = () => pasted != null || field.Text != initialKey || body.Text != initialValue;
            commitDraft = Commit;
            // Avoid parallel edits against an old tree while a node is being edited.
            edit.IsReadOnly = true;
            note.Text = "Enter 保存，Esc 取消。普通文字会自动加引号，数字字符串请手动加引号。";
            var target = parent is JsonObject && (add || focusKey) ? field : body;
            Dispatcher.InvokeAsync(() => { if (row.Header == editor) { row.BringIntoView(); target.Focus(); target.SelectAll(); } }, DispatcherPriority.Loaded);
        }

        int expanded = 0;
        TreeViewItem Branch(JsonNode? parent, string key, JsonNode? node, int depth)
        {
            int n = node switch { JsonObject o => o.Count, JsonArray ar => ar.Count, _ => -1 };
            var text = node switch { JsonObject => "{ " + n + " }", JsonArray => "[ " + n + " ]", _ => node?.ToJsonString(JsonOptions()) ?? "null" };
            var color = node?.GetValueKind() switch { JsonValueKind.String => Palette.Positive, JsonValueKind.Number => Palette.Amber, JsonValueKind.True or JsonValueKind.False => Palette.Purple, _ => Palette.Secondary };
            var name = T(parent == null ? "$" : key, edit.FontSize, Palette.Accent);
            var val = T(text.Length > 300 ? text[..300] + "…" : text, edit.FontSize, color);
            name.MaxWidth = 140; val.MaxWidth = 240;
            void FitRow()
            {
                var room = Math.Max(118, tree.ActualWidth - 205 - depth * 19);
                name.MaxWidth = Math.Clamp(room * .35, 40, 180);
                val.MaxWidth = Math.Max(72, room - Math.Min(name.MaxWidth, name.ActualWidth > 0 ? name.ActualWidth : name.MaxWidth));
            }
            name.ToolTip = key; val.ToolTip = text.Length > 600 ? text[..600] + "…" : text;
            var label = Row(name, val); label.Background = Brushes.Transparent; label.Loaded += (_, _) => FitRow(); label.MouseEnter += (_, _) => FitRow();
            var item = new TreeViewItem { Header = label };
            if (n >= 0)
            {
                var path = node!.GetPath();
                item.Expanded += (_, e) => { if (e.OriginalSource == item) expandedPaths.Add(path); };
                item.Collapsed += (_, e) => { if (e.OriginalSource == item) expandedPaths.Remove(path); };
                label.Children.Add(Small("＋", "添加子节点", () => Modify(item, node, "", null, true), Palette.Positive));
            }
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Hidden };
            actions.Children.Add(Small("复制", "复制 JSON 值", () => copyJson(node?.ToJsonString(JsonOptions()) ?? "null")));
            actions.Children.Add(Small("粘贴", "粘贴到当前值，确认后替换", () =>
            {

                Modify(item, parent, key, node, false, pasted: pasteJson());
            }));
            if (parent != null) actions.Children.Add(Small("删除", "删除节点，可用 Ctrl + Z 撤销", () =>
            {
                RequireNoDraft();
                if (parent is JsonObject o) o.Remove(key); else if (parent is JsonArray ar) ar.RemoveAt(int.Parse(key));
                SaveTree();
            }, Palette.Negative));
            label.Children.Add(actions);
            label.MouseEnter += (_, _) => actions.Visibility = Visibility.Visible;
            label.MouseLeave += (_, _) => actions.Visibility = Visibility.Hidden;
            label.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount != 2) return;
                e.Handled = true; Safe(() => Modify(item, parent, key, node, false, name.IsMouseOver));
            };
            item.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.F2 && item.IsSelected) { e.Handled = true; Safe(() => Modify(item, parent, key, node, false)); } };

            if (n > 0)
            {
                item.Items.Add("…");
                int offset = 0;
                void More()
                {
                    RequireNoDraft();
                    item.Items.RemoveAt(item.Items.Count - 1);
                    if (node is JsonObject obj) foreach (var pair in obj.Skip(offset).Take(150)) item.Items.Add(Branch(obj, pair.Key, pair.Value, depth + 1));
                    if (node is JsonArray arr) for (int i = offset; i < Math.Min(offset + 150, n); i++) item.Items.Add(Branch(arr, i.ToString(), arr[i], depth + 1));
                    offset += 150;
                    if (offset < n) item.Items.Add(B("继续加载", () => Safe(More)));
                }
                item.Expanded += (_, e) => { if (e.OriginalSource == item && offset == 0) Safe(More); };
                item.IsExpanded = restoring ? expandedPaths.Contains(node!.GetPath()) : depth < 3 && n <= 30 && expanded++ < 25 || depth == 0;
            }
            return item;
        }
        void Refresh()
        {
            delay.Stop(); RequireNoDraft(); if (!restoring) expandedPaths.Clear(); tree.Items.Clear(); empty.Visibility = edit.Document.TextLength == 0 ? Visibility.Visible : Visibility.Collapsed; expanded = 0; note.ToolTip = null;
            note.Foreground = C(Palette.Positive);
            if (edit.Text.Length == 0) { note.Text = "粘贴 JSON，或在右侧新建对象和数组"; return; }
            Safe(() =>
            {
                root = JsonNode.Parse(edit.Text);
                tree.Items.Add(Branch(null, "$", root, 0));
                note.Text = $"JSON 有效   ·   {edit.LineCount} 行   ·   {edit.Text.Length:N0} 字符";
            });
        }
        void Toggle(bool open)
        {
            int count = 0;
            void Visit(TreeViewItem item)
            {
                if (open && ++count > 500) return;
                item.IsExpanded = open;
                foreach (var child in item.Items.OfType<TreeViewItem>()) Visit(child);
            }
            foreach (var item in tree.Items.OfType<TreeViewItem>()) Visit(item);
            if (count > 500) note.Text = "大型文档已限制自动展开数量，可手动展开更多节点。";
        }
        var bar = new WrapPanel(); var tools = new WrapPanel();
        void WithCommittedTree(Action action) => Safe(() => { commitDraft?.Invoke(); action(); });
        void ButtonOn(Panel p, string label, Action act, string bg = "Default")
        {
            var button = B(label, () => WithCommittedTree(act), bg, 9); button.Margin = new(0, 0, 5, 4); button.Padding = new(9, 7, 9, 7); p.Children.Add(button);
        }
        void OpenFile(string path)
        {
            if (Unsaved() && !ConfirmDiscard("打开文件会替换当前未保存的 JSON，继续吗？")) return;
            var text = File.ReadAllText(path);
            Replace(text);
            originalText = text;
        }
        void SaveFile()
        {
            var path = chooseJsonSaveFile();
            if (path == null) return;
            var text = edit.Text;
            var temp = Path.Combine(Path.GetDirectoryName(path)!, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, text);
                File.Move(temp, path, true);
                originalText = text;
            }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        void Transform(string action)
        {
            var source = edit.Text;
            Replace(JsonTransform(action, source, Spaces()));
            RememberTool(15, new(DateTimeOffset.Now, action, source));
        }
        ButtonOn(bar, "格式化", () => Transform("格式化"), "Primary"); ButtonOn(bar, "压缩", () => Transform("压缩"));

        ButtonOn(bar, "打开", () => { var d = new OpenFileDialog { Filter = "JSON 或文本|*.json;*.txt|所有文件|*.*" }; if (d.ShowDialog() == true) OpenFile(d.FileName); });
        ButtonOn(bar, "保存", SaveFile);
        HistoryHeader(15, () => WithCommittedTree(() => ShowToolLog(15, entry =>
        {
            if (entry.Input != edit.Text && (!Unsaved() || ConfirmDiscard("回填会替换当前未保存的 JSON，继续吗？")))
                Replace(entry.Input);
        })));
        ButtonOn(bar, "复制", () => Clipboard.SetText(edit.Text)); ButtonOn(bar, "清空", () => Replace(""));
        ButtonOn(bar, "全展开", () => Toggle(true)); ButtonOn(bar, "全折叠", () => Toggle(false));
        bar.Children.Add(indent); bar.Children.Add(font);
        foreach (string label in new[] { "添加转义", "去除转义", "中文转 Unicode", "Unicode 转中文", "转查询参数" }) ButtonOn(tools, label, () => Transform(label));
        ButtonOn(tools, "撤销", () => edit.Undo()); ButtonOn(tools, "重做", () => edit.Redo());
        Add(bar); Add(area, 5); Add(tools, 9); Add(note, 3);
        void Resize() => area.Height = Math.Clamp(ActualHeight - 318 - Math.Max(0, bar.ActualHeight - 40) - Math.Max(0, tools.ActualHeight - 40), 240, 1600);
        SizeChangedEventHandler resize = (_, _) => Resize(); bar.SizeChanged += resize; tools.SizeChanged += resize; TrackSize(area, Resize);
        // Unloaded can run after this cached editor has already been reattached.
        // Stop only when navigating away, never on a delayed visual tree event.
        leaveView = delay.Stop;
        resumeView = () =>
        {
            leaveView = delay.Stop;
            edit.TextArea.TextView.Redraw();
            if (tree.Items.Count == 0 && commitDraft == null) Refresh();
        };
        edit.TextChanged += (_, _) => { empty.Visibility = Visibility.Collapsed; tree.Items.Clear(); delay.Stop(); delay.Start(); };
        delay.Tick += (_, _) => Refresh();
        font.SelectionChanged += (_, _) =>
        {
            int size = int.Parse(font.SelectedItem.ToString()![..2]);
            if (size == edit.FontSize) return;
            WithCommittedTree(() => { edit.FontSize = size; Refresh(); });
            if (size != edit.FontSize) font.SelectedItem = $"{edit.FontSize}px";
        };
        shortcut = e =>
        {
            if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
            if (e.Key == System.Windows.Input.Key.S) { e.Handled = true; WithCommittedTree(SaveFile); return; }
            if (commitDraft != null || System.Windows.Input.Keyboard.FocusedElement is TextBox || edit.IsKeyboardFocusWithin) return;
            if (e.Key == System.Windows.Input.Key.Z) { edit.Undo(); e.Handled = true; }
            if (e.Key == System.Windows.Input.Key.Y) { edit.Redo(); e.Handled = true; }
        };
        jsonImport = file => WithCommittedTree(() => OpenFile(file)); Refresh();
    }
}





