using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

using System.Windows.Markup;

partial class Box : Window
{
    static readonly string AppVersion = typeof(Box).Assembly.GetName().Version!.ToString(3);
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--test") { Smoke.Test(args[1]).GetAwaiter().GetResult(); return; }
#pragma warning disable WPF0001
        if (args.Length == 2 && args[0] == "--extras") { CheckExtras(args[1]).GetAwaiter().GetResult(); return; }
        var app = new Application { ThemeMode = ThemeMode.Dark };
        bool audit = args.Length == 2 && args[0] == "--audit";
        if (audit) { store = Directory.CreateDirectory(Path.Combine(args[1], "audit-" + Guid.NewGuid().ToString("N"))).FullName; }
        var box = new Box(); if (args is ["--task-check", var tdir]) box.Loaded += async (_, _) => await box.CheckTaskDashboard(tdir); if (args is ["--qwen-check", var qdir]) box.Loaded += async (_, _) => await box.CheckQwen(qdir); if (audit) box.Loaded += async (_, _) => await box.Audit(args[1]); if (args.Length == 2 && args[0] == "--ui") box.Loaded += async (_, _) => await box.CheckUI(args[1]); if (args is ["--compare"]) box.Tool(21, null); app.Run(box);
    }
    static string[] labels = ["视频剪辑", "音频剪辑", "提取音频", "图片转格式", "图片压缩", "Word 转 PDF", "语音转文字", "语音模型", "输出文件夹", "ICO 生成", "图片裁剪", "视频转 GIF", "音量调整", "PDF 转图片", "图片转 PDF", "JSON 格式化", "Base64 编解码", "时间戳转换", "正则测试", "文件哈希", "二维码生成", "文本对比", "批量重命名", "提示词管理", "Codex 用量", "货币转换"];
    static string[] hints = ["多段保留、删除与拼接", "裁剪音乐与录音", "从视频导出独立音轨", "PNG、JPG、WebP、BMP", "调整画质与体积", "保留原文档排版", "离线生成文字或字幕", "管理 Whisper 和 Qwen", "浏览已导出的文件", "生成多尺寸图标", "拖动框选画面", "截取片段生成动图", "调整音频或视频音量", "逐页导出 PNG 或 JPG", "多张图片合成一份文档", "格式化、转义与树形编辑", "UTF-8 文本转换", "秒、毫秒与本地时间", "匹配内容与位置", "SHA-256、SHA-512、MD5", "生成并保存 PNG", "逐字高亮，定位增删改", "替换、前后缀与编号", "整理、搜索与复制提示词", "本地会话与 Token 趋势", "多币种换算与手动汇率"];
    static string[] formats = ["mp4", "mp3 wav flac m4a", "mp3 wav flac m4a", "png jpg webp bmp", "webp jpg", "pdf", "txt srt", "", "", "ico", "png jpg webp", "gif", "mp3 wav flac m4a", "png jpg", "pdf"];
    static string[] types = ["mp4 mov mkv avi webm m4v ts flv", "mp3 wav flac m4a aac ogg wma opus", "png jpg jpeg webp bmp tif tiff avif", "doc docx rtf"];
    static int[][] groups = [[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, CurrencyTool], [3, 4, 9, 10, 14], [0, 2, 11, 12, 6], [1, 2, 12, 6, 7], [5, 13, 14], [], [], [15, 16, 17, 18, 19, 20, 21], [22, 19], [23, 24]];
    static string[] icons = ["\uE8C6", "\uE8D6", "\uE896", "\uEB9F", "\uE73F", "\uEA90", "\uE720", "\uE950", "\uE8B7", "\uE7F4", "\uE7A8", "\uE714", "\uE767", "\uE91B", "\uEA90", "\uE943", "\uE8AB", "\uE823", "\uE721", "\uE72E", "\uED14", "\uE8C8", "\uE8AC", "\uE8BD", "\uE9D9", "\uE8C7"];
    static string[] colors = ["#AE97FF", "#62DBCD", "#5CD6AE", "#7CAFFF", "#75C7FF", "#FF967C", "#FFCD78", "#DF9CFB", "#B1B8CC", "#82BCFF", "#78D9FF", "#BF97FF", "#72E4CA", "#FF987D", "#FFBC91", "#7FABFF", "#C699FF", "#69D6C0", "#FF9D92", "#FFCD78", "#83D2FF", "#BEA1FF", "#F6B886", "#70DCC5", "#83B4FF", "#65DDB9"];
    static string[] categories = ["全部工具", "图片处理", "视频处理", "音频处理", "文档处理", "任务记录", "设置", "开发者工具", "文件工具", "AI 工具"];
    static string[] glyphs = ["\uECA5", "\uEB9F", "\uE714", "\uE8D6", "\uE8A5", "\uE81C", "\uE713", "\uE943", "\uE8B7", "\uE9D9"];
    static string store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniBox");
    string dir = "", model = "";
    StackPanel page = new(), nav = new();
    ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    TextBlock status = T("", 12, "#64D9B0"), count = T("", 12);
    MediaElement? player;
    DispatcherTimer timer = new();
    const int CurrencyTool = 25, AiCategory = 9, FilePreviewScreen = int.MaxValue;
    int screen = -1;
    public record Entry(string Name, string State, string Result, double? Seconds = null);
    List<Entry> history = [];
    Queue<Job> queue = new();
    Job? current;
    static Brush C(string s) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));
    static TextBlock T(string s, double size = 14, string color = "#F4F5F8", bool bold = false) => new() { Text = s, FontSize = size, Foreground = C(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    static TextBlock Glyph(string s, int size = 17, string color = "#CBD0DA")
    {
        var t = T(s, size, color); t.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"); return t;
    }
    static StackPanel Row(params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var e in items) { if (p.Children.Count > 0) ((FrameworkElement)e).Margin = new(10, 0, 0, 0); p.Children.Add(e); }
        return p;
    }
    static Button B(object content, Action click, string bg = "#282B36", int pad = 13)
    {
        var b = new Button { Content = content, Padding = new(pad, 10, pad, 10), Background = C(bg), Foreground = Brushes.White, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
        b.Template = (ControlTemplate)XamlReader.Parse("""
    <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button">
    <Border Name="box" Background="{TemplateBinding Background}" BorderThickness="1" BorderBrush="{TemplateBinding BorderBrush}" CornerRadius="10" Padding="{TemplateBinding Padding}">
    <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/></Border>
    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="box" Property="BorderBrush" Value="#8397FF"/><Setter TargetName="box" Property="Opacity" Value=".82"/></Trigger></ControlTemplate.Triggers></ControlTemplate>
    """);
        b.BorderBrush = Brushes.Transparent; b.Click += (_, _) => click(); return b;
    }
    void Add(FrameworkElement e, int top = 14) { e.Margin = new(0, top, 0, 0); page.Children.Add(e); }
    void Head(string title, string hint) { Add(T(title, 25, bold: true), 0); Add(T(hint, 13, "#A2A9B9"), 6); }
    static void Note(string s) => MessageBox.Show(s, "OmniBox");
    static void Open(string path)
    {
        try { if (!path.StartsWith("https://")) Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception ex) { Note(ex.Message); }
    }
    Box()
    {
        Title = $"OmniBox  v{AppVersion}"; Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/OmniBox.ico")); Width = 1030; Height = 790; MinWidth = 850; MinHeight = 580; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = C("#101116"); FontFamily = new("Segoe UI, Microsoft YaHei UI"); FontSize = 14;
        Directory.CreateDirectory(store);
        if (File.Exists(store + "/dir")) dir = File.ReadAllText(store + "/dir");
        if (File.Exists(store + "/model")) model = File.ReadAllText(store + "/model");
        LoadSpeechSettings();
        try { history = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(store + "/tasks.json")) ?? []; } catch { }
        var root = new DockPanel { Background = Background }; Content = root;
        var foot = new DockPanel { Background = C("#171920"), Height = 38 };
        DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
        count.Margin = new(18, 0, 24, 0); DockPanel.SetDock(count, Dock.Right); foot.Children.Add(count);
        status.Margin = new(22, 0, 0, 0); DockPanel.SetDock(status, Dock.Left); foot.Children.Add(status); SetupPerformance(foot);
        root.Children.Add(new Border { Width = 178, Background = C("#15171E"), Padding = new(15, 23, 15, 12), Child = new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
        scroll.Content = page; page.Margin = new(30, 26, 30, 24); root.Children.Add(scroll);
        EnableNavigation(); AllowDrop = true;
        PreviewDragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        PreviewDrop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) { if (page.Tag is Action<string[], double> compare) compare(files, e.GetPosition(page).X); else Choose(files, screen >= 10 && screen != FilePreviewScreen ? screen - 10 : -1); } e.Handled = true; };
        Closing += (_, e) => { if (current != null || installingQwen) { e.Cancel = true; Note("任务仍在处理中，请完成后再关闭。"); } else { setup?.Cancel(); Reset(); } };
        Update(); Home(0);
    }
    void Reset()
    {
        jsonImport = null; shortcut = null; timer.Stop(); timer = new() { Interval = TimeSpan.FromMilliseconds(150) }; player?.Close(); player = null;
        page.Children.Clear(); scroll.ScrollToTop();
    }
    void DrawNav(int id)
    {
        nav.Children.Clear();
        var brand = Row(new Image { Source = Icon, Width = 30, Height = 30 }, T("OmniBox", 21, bold: true)); brand.Margin = new(6, 0, 0, 16); nav.Children.Add(brand); NavigationButtons();
        void Link(string icon, string title, bool active, Action open, int gap = 4)
        {
            var color = active ? "#B8C7FF" : "#B7BDCA";
            var button = B(Row(Glyph(icon, 16, color), T(title, 14, color, active)), open,
                active ? "#28304B" : "Transparent");
            button.Margin = new(0, gap, 0, 0);
            nav.Children.Add(button);
        }
        foreach (int i in new[] { 0, 1, 2, 3, 4, AiCategory, 7, 8 })
        {
            bool active = id == i || (i == AiCategory && groups[AiCategory].Contains(id - 10));
            Link(glyphs[i], categories[i], active, () => Home(i));
        }
        Link(icons[CurrencyTool], labels[CurrencyTool], id == 10 + CurrencyTool, () => Tool(CurrencyTool, null));
        Link(glyphs[5], categories[5], id == 5, () => Home(5), 28);
        Link(glyphs[6], categories[6], id == 6, () => Home(6));
    }
    void Home(int id)
    {
        StartPage(id);
        if (id == 5) { Records(); return; }
        if (id == 6)
        {
            Head("设置", "文件与任务记录保存在本机。");
            Add(Row(T($"OmniBox  v{AppVersion}   ·   Windows x64",15,bold:true),B("查看发布版本",()=>Open("https://github.com/handsomedogx/OmniBox/releases"))));
            Folder();
            Add(T("本地组件", 17, bold: true), 32);
            if (!MediaAvailable()) MediaPrompt();
            foreach (var exe in new[] { "ffmpeg", "ffprobe" }) try { Add(T(Engine.Bin(exe))); } catch (Exception ex) { Add(T(ex.Message)); }
            Add(T(Type.GetTypeFromProgID("Word.Application") == null ? "未安装 Word" : "Microsoft Word 已安装"));
            Models(() => Home(6)); return;
        }
        Head(id == 0 ? "你的本地工具箱" : categories[id], id == AiCategory ? "管理常用提示词，查看本地 Codex 会话用量。" : "文件留在本机，离线也能处理。");
        if (id == 0 && !MediaAvailable()) MediaPrompt();
        if (id is not (7 or AiCategory)) DropBox(id == 8 ? 22 : -1);
        if (id != 0)
        {
            if (id != AiCategory) Add(T("可用工具", 17, bold: true), 23);
            Cards(groups[id]);
            return;
        }
        Add(T("常用工具", 17, bold: true), 23);
        Cards(groups[0][..9]);
        Add(T("图片、影音与 PDF", 17, bold: true), 23);
        Cards(groups[0][9..15]);
        Add(T("开发者、文件与换算工具", 17, bold: true), 23);
        Cards(groups[0][15..]);
        Add(T(categories[AiCategory], 17, bold: true), 23);
        Cards(groups[AiCategory]);
    }
    void DropBox(int id)
    {
        var p = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var icon = Glyph("\uE898", 29, "#9AACFF"); icon.HorizontalAlignment = HorizontalAlignment.Center; p.Children.Add(icon);
        var title = T("拖入文件，或点击选择", 16, bold: true); title.Margin = new(0, 10, 0, 4); title.HorizontalAlignment = HorizontalAlignment.Center; p.Children.Add(title);
        var hint = T(id is 19 or 22 ? "支持任意本地文件" : id < 0 ? "自动匹配可用工具  ·  支持批量处理" : string.Join("  ", Allowed(id)).ToUpperInvariant(), 12, "#A4ACC2");
        hint.HorizontalAlignment = HorizontalAlignment.Center; hint.TextWrapping = TextWrapping.Wrap; p.Children.Add(hint);
        var b = B(p, () => Pick(id), "#191D2C"); b.HorizontalContentAlignment = HorizontalAlignment.Center; b.Height = 145; b.BorderBrush = C("#394465"); Add(b, 22);
    }
    void Cards(int[] ids, string[]? files = null)
    {
        var grid = new UniformGrid { Columns = ids == groups[AiCategory] ? 2 : 3 };
        foreach (var id in ids)
        {
            var p = new StackPanel();
            p.Children.Add(new Border { Child = Glyph(icons[id], 18, colors[id]), Padding = new(9), CornerRadius = new(10), Background = C("#1E" + colors[id][1..]), HorizontalAlignment = HorizontalAlignment.Left });
            var t = T(labels[id], 15, bold: true); t.Margin = new(0, 9, 0, 3); p.Children.Add(t); p.Children.Add(T(hints[id], 12, "#A1A9B9"));
            var b = B(p, () => { if (id == 7) Home(6); else if (id == 8) OpenOutput(); else Tool(id, files); }, "#191B23", 17);
            b.Height = 118; b.Margin = new(5); b.BorderBrush = C("#2B2E39"); grid.Children.Add(b);
        }
        Add(grid); grid.Margin = new(-5, 9, -5, 0);
    }
    static string[] Allowed(int id) => (id switch { 19 or 22 => "*", 13 => "pdf", 0 or 2 or 11 => types[0], 1 => types[1], 3 or 4 or 9 or 10 or 14 => types[2], 5 => types[3], 6 or 12 => types[0] + " " + types[1], _ => "*" }).Split(' ');
    void Pick(int id)
    {
        var d = new OpenFileDialog { Multiselect = true, Filter = "支持的文件|*." + string.Join(";*.", Allowed(id)) };
        if (d.ShowDialog() == true) Choose(d.FileNames, id);
    }
    void Choose(string[] files, int id)
    {
        if (screen == 8) id = 22;
        if (files.Length == 1 && File.Exists(files[0]) && (id == 15 || Path.GetExtension(files[0]).Equals(".json", StringComparison.OrdinalIgnoreCase)) && id is not (19 or 22))
        {
            try { if (id == 15 && jsonImport != null) jsonImport(files[0]); else { jsonDraft = File.ReadAllText(files[0]); Tool(15, null); } } catch (Exception e) { Note(e.Message); }
            return;
        }
        if (!files.All(File.Exists)) { Note("请选择文件"); return; }
        if (id is 19 or 22) { Tool(id, files); return; }
        var ids = Enumerable.Range(0, 15).Where(i => i != 7 && i != 8).Where(i => files.All(f => File.Exists(f) && Allowed(i).Contains(Path.GetExtension(f).TrimStart('.').ToLowerInvariant()))).ToArray();
        if (ids.Length == 0 && id < 0) ids = [19, 22]; if (ids.Length == 0) { Note("没有适用于全部文件的工具，请按文件类型分批添加。"); return; }
        if (ids.Contains(id)) { Tool(id, files); return; }
        StartPage(FilePreviewScreen); FileSelection(files); ToolSections(ids.Union([19, 22]).ToArray(), files);
    }

}

