using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Microsoft.Win32;

partial class Box
{
    sealed class Highlights(string foreground, string background) : DocumentColorizingTransformer
    {
        readonly Brush ink = C(foreground), fill = C(background);
        public SpanChange[] Ranges = [];
        protected override void ColorizeLine(DocumentLine line)
        {
            int lo = 0, hi = Ranges.Length;
            while (lo < hi) { var mid = (lo + hi) / 2; if (Ranges[mid].End <= line.Offset) lo = mid + 1; else hi = mid; }
            for (int i = lo; i < Ranges.Length && Ranges[i].Start < line.EndOffset; i++)
            {
                var start = Math.Max(line.Offset, Ranges[i].Start);
                var end = Math.Min(line.EndOffset, Ranges[i].End);
                if (start < end) ChangeLinePart(start, end, p => { p.TextRunProperties.SetBackgroundBrush(fill); p.TextRunProperties.SetForegroundBrush(ink); });
            }
        }
    }
    void ComparePage()
    {
        const string red = Palette.Negative, green = Palette.Positive, muted = Palette.Muted;
        var changes = new List<Change>();
        var leftPaint = new Highlights(Palette.Negative, Palette.Removed);
        var rightPaint = new Highlights(Palette.Positive, Palette.Added);
        var edits = new Grid();
        edits.ColumnDefinitions.Add(new()); edits.ColumnDefinitions.Add(new() { Width = new(12) }); edits.ColumnDefinitions.Add(new());
        var spaces = new CheckBox { Content = "忽略空白", VerticalAlignment = VerticalAlignment.Center };
        var fold = new CheckBox { Content = "忽略大小写", VerticalAlignment = VerticalAlignment.Center };
        var sync = new CheckBox { Content = "同步滚动", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        var summary = T("等待输入", 15, bold: true);
        var minus = T("", 13, red); var plus = T("", 13, green);
        var pos = T("", 12, muted);
        var rows = new StackPanel();
        var list = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Button Mini(string text, Action action, string bg = "Default")
        {
            var btn = B(text, () => { try { action(); } catch (Exception e) { Note(e.Message); } }, bg, 10);
            btn.Padding = new(10, 6, 10, 6); btn.FontSize = 13; return btn;
        }
        TextEditor Pane(int col, string name, string accent, Highlights paint)
        {
            var editor = new TextEditor { ShowLineNumbers = true, WordWrap = true, Background = C(Palette.Panel), Foreground = C(Palette.Text), LineNumbersForeground = C(Palette.Muted), FontFamily = new("Consolas, Microsoft YaHei UI"), FontSize = 16, Padding = new(10, 14, 10, 12), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            editor.TextArea.Caret.CaretBrush = editor.Foreground;
            editor.TextArea.TextView.LineTransformers.Add(paint);
            var placeholder = T(col == 0 ? "在这里粘贴原文…" : "在这里粘贴修改后的文本…", 14, Palette.Muted);
            placeholder.Margin = new(43, 15, 0, 0); placeholder.VerticalAlignment = VerticalAlignment.Top; placeholder.IsHitTestVisible = false;
            var count = T("0 字", 12, muted);
            var body = new Grid(); body.Children.Add(editor); body.Children.Add(placeholder);
            void Put(string value) { editor.Document.Replace(0, editor.Document.TextLength, value); editor.ScrollToHome(); editor.Focus(); }
            var tools = Row(Mini("打开", () =>
            {
                var file = new OpenFileDialog { Filter = "文本文件|*.txt;*.md;*.csv;*.json;*.xml;*.log;*.srt;*.cs;*.js;*.html|所有文件|*.*" };
                if (file.ShowDialog() == true && AllowReplace(editor))
                {
                    Put(File.ReadAllText(file.FileName));
                    editor.Document.UndoStack.MarkAsOriginalFile();
                }
            }), Mini("粘贴", () => { if (Clipboard.ContainsText()) Put(Clipboard.GetText()); }), Mini("复制", () => Clipboard.SetText(editor.Text)));
            var top = new DockPanel { Background = C(Palette.Panel) };
            tools.Margin = new(0, 8, 10, 8); DockPanel.SetDock(tools, Dock.Right); top.Children.Add(tools);
            var heading = Row(T(name, 15, accent, true), count); heading.Margin = new(14, 0, 0, 0); top.Children.Add(heading);
            var panel = new DockPanel(); DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top); panel.Children.Add(body);
            var border = new Border { CornerRadius = new(9), BorderBrush = C(Palette.Outline), BorderThickness = new(1), Child = panel, Background = C(Palette.Panel), Padding = new(1) };
            Grid.SetColumn(border, col); edits.Children.Add(border);
            editor.TextChanged += (_, _) =>
            {
                placeholder.Visibility = editor.Document.TextLength == 0 ? Visibility.Visible : Visibility.Collapsed;
                count.Text = StringInfo.ParseCombiningCharacters(editor.Text).Length.ToString("N0") + " 字";
            };
            return editor;
        }
        var left = Pane(0, "原文", red, leftPaint); var right = Pane(2, "新文本", green, rightPaint);
        static bool Unsaved(TextEditor editor) => editor.Document.TextLength != 0 && !editor.Document.UndoStack.IsOriginalFile;
        bool AllowReplace(params TextEditor[] editors) =>
            !editors.Any(Unsaved) || ConfirmDiscard("打开文件会替换当前未保存的对比文本，继续吗？");
        editorChanges[screen] = () => Unsaved(left) || Unsaved(right);
        void PutFile(TextEditor editor, string text) { editor.Document.Replace(0, editor.Document.TextLength, text); editor.ScrollToHome(); }
        page.Tag = (Action<string[], double>)((files, x) =>
        {
            try
            {
                if (files.Length is < 1 or > 2) throw new Exception("请拖入一到两个文本文件");
                if (files.Any(f => !File.Exists(f) || new FileInfo(f).Length > 8000000)) throw new Exception("拖入的文件需为 8 MB 以内的文本文件");
                var texts = files.Select(f => File.ReadAllText(f, new System.Text.UTF8Encoding(false, true))).ToArray();
                if (texts.Any(t => t.Contains((char)0))) throw new Exception("请拖入文本文件");
                TextEditor[] targets = texts.Length == 2 ? [left, right] : [x < page.ActualWidth / 2 ? left : right];
                if (!AllowReplace(targets)) return;
                for (int i = 0; i < targets.Length; i++)
                {
                    PutFile(targets[i], texts[i]);
                    targets[i].Document.UndoStack.MarkAsOriginalFile();
                }
            }
            catch (Exception ex) { Note(ex.Message); }
        });
        bool scrolling = false;
        void Link(TextEditor source, TextEditor dest)
        {
            source.TextArea.TextView.ScrollOffsetChanged += (_, _) =>
            {
                if (scrolling || sync.IsChecked != true) return;
                scrolling = true;
                try { dest.ScrollToVerticalOffset(source.VerticalOffset); } finally { scrolling = false; }
            };
        }
        Link(left, right); Link(right, left);
        int active = -1;
        const int perPage = 60;
        static string Visible(string s) => s.Replace("\r\n", "↵").Replace("\n", "↵").Replace("\r", "↵").Replace("\t", "⇥").Replace(" ", "·");
        void Jump(int i)
        {
            if (changes.Count == 0) return;
            int previous = active; active = (i + changes.Count) % changes.Count;
            if (active / perPage != previous / perPage) Render();
            var c = changes[active];
            scrolling = true;
            try
            {
                void Show(TextEditor editor, SpanChange span)
                {
                    var point = editor.Document.GetLocation(span.Start);
                    editor.ScrollTo(point.Line, point.Column);
                    editor.Select(span.Start, span.End - span.Start);
                }
                Show(left, c.Old); Show(right, c.New);
            }
            finally { scrolling = false; }
            for (int n = 0; n < rows.Children.Count; n++) if (rows.Children[n] is Button button)
                button.BorderBrush = n == active % perPage ? C(Palette.Focus) : Brushes.Transparent;
            ((FrameworkElement)rows.Children[active % perPage]).BringIntoView();
            pos.Text = $"{active + 1} / {changes.Count}";
        }
        void Render()
        {
            rows.Children.Clear();
            if (changes.Count == 0) return;
            int start = Math.Max(0, active) / perPage * perPage;
            var a = left.Text; var b = right.Text;
            for (int index = start; index < Math.Min(changes.Count, start + perPage); index++)
            {
                int i = index; var c = changes[i];
                var point = left.Document.GetLocation(c.Old.Start);
                var panel = new DockPanel();
                var kind = T(c.Kind, 13, c.Kind == "删除" ? red : c.Kind == "新增" ? green : Palette.Amber, true);
                kind.Width = 46; panel.Children.Add(kind);
                var location = T($"行 {point.Line}  ·  列 {point.Column}", 12, muted); location.Width = 116; panel.Children.Add(location);
                var line = T("", 15); line.TextWrapping = TextWrapping.Wrap; line.TextTrimming = TextTrimming.None;
                void Snippet(string text, SpanChange span, bool deletion)
                {
                    if (span.Count == 0) return;
                    var value = text[span.Start..span.End]; if (span.Count > 140) value = new StringInfo(value).SubstringByTextElements(0, 140) + "…";
                    var run = new Run(Visible(value)) { Foreground = C(deletion ? red : green), Background = C(deletion ? Palette.Removed : Palette.Added) };
                    if (deletion) run.TextDecorations = TextDecorations.Strikethrough;
                    line.Inlines.Add(run);
                }
                Snippet(a, c.Old, true);
                if (c.Old.Count > 0 && c.New.Count > 0) line.Inlines.Add(new Run("   →   ") { Foreground = C(muted) });
                Snippet(b, c.New, false); panel.Children.Add(line);
                var btn = B(panel, () => Jump(i), Palette.Panel, 14);
                btn.HorizontalContentAlignment = HorizontalAlignment.Stretch; btn.Margin = new(0, 0, 0, 5);
                btn.ToolTip = "点击定位两侧原文"; rows.Children.Add(btn);
            }
        }
        var copy = Mini("复制差异", () => Clipboard.SetText(Report(left.Text, right.Text, changes)));
        var prev = Mini("上一处", () => Jump(active < 0 ? changes.Count - 1 : active - 1));
        var next = Mini("下一处", () => Jump(active + 1));
        CancellationTokenSource? pending = null;
        DateTimeOffset? lastEdit = null;
        HistoryHeader(21, () => ShowToolLog(21, entry =>
        {
            if ((Unsaved(left) || Unsaved(right)) && !ConfirmDiscard("回填会替换当前两侧的对比文本，继续吗？")) return;
            spaces.IsChecked = entry.IgnoreSpaces;
            fold.IsChecked = entry.IgnoreCase;
            PutFile(left, entry.Input);
            PutFile(right, entry.Extra);
            Recalculate(false);
        }), Mini("交换左右", () => { var a = left.Text; PutFile(left, right.Text); PutFile(right, a); }),
            Mini("清空", () => { left.Document.Replace(0, left.Document.TextLength, ""); right.Document.Replace(0, right.Document.TextLength, ""); }));
        var filters = new DockPanel(); var options = Row(spaces, fold, sync); DockPanel.SetDock(options, Dock.Right); filters.Children.Add(options);
        filters.Children.Add(T("输入或拖入文本文件，自动对比。", 13, muted)); Add(filters, 13);
        Add(edits, 17);
        var stats = new DockPanel(); var controls = Row(pos, prev, next, copy); DockPanel.SetDock(controls, Dock.Right); stats.Children.Add(controls); stats.Children.Add(Row(summary, minus, plus)); Add(stats, 18);
        Add(list, 10);
        TrackSize(edits, () => { double h = Math.Max(365, ActualHeight - 305); edits.Height = h * .61; list.Height = h * .39; });
        void Paint()
        {
            leftPaint.Ranges = changes.Select(c => c.Old).Where(s => s.Count > 0).ToArray();
            rightPaint.Ranges = changes.Select(c => c.New).Where(s => s.Count > 0).ToArray();
            left.TextArea.TextView.Redraw(); right.TextArea.TextView.Redraw();
            copy.IsEnabled = prev.IsEnabled = next.IsEnabled = changes.Count > 0;
            copy.Opacity = prev.Opacity = next.Opacity = changes.Count > 0 ? 1 : .4;
        }
        async void Recalculate(bool save = true)
        {
            pending?.Cancel(); pending = new(); var ct = pending.Token;
            active = -1; changes = []; minus.Text = plus.Text = pos.Text = ""; rows.Children.Clear(); Paint();
            if (!save || left.Document.TextLength == 0 || right.Document.TextLength == 0) lastEdit = null;
            if (left.Document.TextLength == 0 && right.Document.TextLength == 0) { summary.Text = "等待输入"; return; }
            summary.Text = "对比中…";
            try
            {
                await Task.Delay(180, ct);
                string a = left.Text, b = right.Text;
                bool skip = spaces.IsChecked == true, folded = fold.IsChecked == true;
                var diff = await Task.Run(() => Compare(a, b, skip, folded, ct), ct);
                if (ct.IsCancellationRequested) return;
                changes = diff; Paint();
                if (save && a.Length > 0 && b.Length > 0)
                {
                    var now = DateTimeOffset.Now;
                    RememberTool(21, new(now, "文本对比", a, b, IgnoreSpaces: skip, IgnoreCase: folded), lastEdit);
                    lastEdit = now;
                }
                if (changes.Count == 0) { summary.Text = a == b ? "两段文本完全相同" : "按当前选项无差异"; return; }
                summary.Text = $"{changes.Count} 处差异";
                minus.Text = $"− 删除 {diff.Sum(c => c.Old.Count)} 字"; plus.Text = $"+ 新增 {diff.Sum(c => c.New.Count)} 字";
                Render(); list.ScrollToTop();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { summary.Text = "无法完成对比"; summary.ToolTip = ex.Message; }
        }
        left.TextChanged += (_, _) => Recalculate(); right.TextChanged += (_, _) => Recalculate();
        fold.Click += (_, _) => Recalculate(); spaces.Click += (_, _) => Recalculate();
        Recalculate(false);
    }
}


