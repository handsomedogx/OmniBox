using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

partial class Box : Window
{
    static readonly string AppVersion = typeof(Box).Assembly.GetName().Version!.ToString(3);
    static bool IsCheckRun { get; set; }
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--test") { Smoke.Test(args[1]).GetAwaiter().GetResult(); return; }
#pragma warning disable WPF0001
        if (args.Length == 2 && args[0] == "--extras") { CheckExtras(args[1]).GetAwaiter().GetResult(); return; }
        IsCheckRun = args is ["--audit" or "--quality-check" or "--workbench-check" or "--task-check" or "--qwen-check" or "--ui", _];
        bool audit = args is ["--audit", _];
        if (audit) store = Directory.CreateDirectory(Path.Combine(args[1], "audit-" + Guid.NewGuid().ToString("N"))).FullName;
        if (args is ["--workbench-check" or "--quality-check", var output])
            store = Directory.CreateDirectory(Path.Combine(output, Guid.NewGuid().ToString("N"))).FullName;

        var app = new Application();
        ApplyAppearance(ReadDarkMode());
        var box = new Box();
        if (args is ["--quality-check", var qualityDir]) box.Loaded += async (_, _) => await box.CheckQuality(qualityDir);
        if (args is ["--workbench-check", var workbenchDir]) box.Loaded += async (_, _) => await box.CheckWorkbench(workbenchDir);
        if (args is ["--task-check", var tdir]) box.Loaded += async (_, _) => await box.CheckTaskDashboard(tdir);
        if (args is ["--qwen-check", var qdir]) box.Loaded += async (_, _) => await box.CheckQwen(qdir);
        if (audit) box.Loaded += async (_, _) => await box.Audit(args[1]);
        if (args is ["--ui", var uiDir]) box.Loaded += async (_, _) => await box.CheckUI(uiDir);
        if (args is ["--compare"]) box.Tool(21, null);
        app.Run(box);
    }
    static string[] labels = ["视频剪辑", "音频剪辑", "提取音频", "图片转格式", "图片压缩", "Word 转 PDF", "语音转文字", "语音模型", "输出文件夹", "ICO 生成", "图片裁剪", "视频转 GIF", "音量调整", "PDF 转图片", "图片转 PDF", "JSON 格式化", "Base64 编解码", "时间戳转换", "正则测试", "文件哈希", "二维码生成", "文本对比", "批量重命名", "提示词管理", "Codex 用量", "货币转换"];
    static string[] hints = ["多段保留、删除与拼接", "裁剪音乐与录音", "从视频导出独立音轨", "PNG、JPG、WebP、BMP", "调整画质与体积", "保留原文档排版", "离线生成文字或字幕", "管理 Whisper 和 Qwen", "浏览已导出的文件", "生成多尺寸图标", "拖动框选画面", "截取片段生成动图", "调整音频或视频音量", "逐页导出 PNG 或 JPG", "多张图片合成一份文档", "格式化、转义与树形编辑", "UTF-8 文本转换", "秒、毫秒与本地时间", "匹配内容与位置", "SHA-256、SHA-512、MD5", "生成并保存 PNG", "逐字高亮，定位增删改", "替换、前后缀与编号", "整理、搜索与复制提示词", "本地会话与 Token 趋势", "多币种换算与手动汇率"];
    static string[] formats = ["mp4", "mp3 wav flac m4a", "mp3 wav flac m4a", "png jpg webp bmp", "webp jpg", "pdf", "txt srt", "", "", "ico", "png jpg webp", "gif", "mp3 wav flac m4a", "png jpg", "pdf"];
    static string[] types = ["mp4 mov mkv avi webm m4v ts flv", "mp3 wav flac m4a aac ogg wma opus", "png jpg jpeg webp bmp tif tiff avif", "doc docx rtf"];
    static int[][] groups = [Enumerable.Range(0, labels.Length).ToArray(), [3, 4, 9, 10, 14], [0, 2, 11, 12, 6], [1, 2, 12, 6, 7], [5, 13, 14], [], [], [15, 16, 17, 18, 19, 20, 21], [22, 19], [23, 24]];
    static string[] categories = ["全部工具", "图片处理", "视频处理", "音频处理", "文档处理", "任务记录", "设置", "开发者工具", "文件工具", "AI 工具"];
    static string store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniBox");
    string dir = "", model = "";
    StackPanel page = new();
    ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    TextBlock status = T("", 12, Palette.Positive), count = T("", 12);
    MediaElement? player;
    DispatcherTimer timer = new();
    const int CurrencyTool = 25, AiCategory = 9, FilePreviewScreen = int.MaxValue;
    int screen = -1;
    public record Entry(string Name, string State, string Result, double? Seconds = null);
    List<Entry> history = [];
    Queue<Job> queue = new();
    Job? current;
    static TextBlock T(string s, double size = 14, string color = Palette.Text, bool bold = false) => new() { Text = s, FontSize = size, Foreground = C(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    static TextBlock Glyph(string s, int size = 17, string color = Palette.Secondary)
    {
        var t = T(s, size, color); t.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"); return t;
    }
    static StackPanel Row(params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var e in items) { if (p.Children.Count > 0) ((FrameworkElement)e).Margin = new(10, 0, 0, 0); p.Children.Add(e); }
        return p;
    }
    static Button B(object content, Action click, string bg = "Default", int pad = 13)
    {
        var style = bg switch
        {
            "Primary" => "PrimaryAction",
            "Danger" => "DangerAction",
            "Default" => "Action",
            _ => "GhostAction"
        };
        var b = new Button { Content = content, Padding = new(pad, 9, pad, 9) };
        b.SetResourceReference(StyleProperty, style);
        if (style == "GhostAction" && bg != "Transparent") b.Background = C(bg);
        b.Click += (_, _) => click();
        return b;
    }
    void Add(FrameworkElement e, int top = 14) { e.Margin = new(0, top, 0, 0); (preferenceSection ?? page).Children.Add(e); }
    void Head(string title, string hint) { Add(T(title, 25, bold: true), 0); Add(T(hint, 13, Palette.Muted), 6); }
    static void Note(string s) => MessageBox.Show(s, "OmniBox");
    static void Open(string path)
    {
        try { if (!path.StartsWith("https://")) Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception ex) { Note(ex.Message); }
    }
    Box()
    {
        Title = $"OmniBox  v{AppVersion}"; Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/OmniBox.ico")); Width = Math.Min(1120, SystemParameters.WorkArea.Width); Height = Math.Min(786, SystemParameters.WorkArea.Height); MinWidth = 850; MinHeight = 580; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true; FontFamily = new("Segoe UI, Microsoft YaHei UI"); FontSize = 14;
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        Directory.CreateDirectory(store);
        if (File.Exists(store + "/dir")) dir = File.ReadAllText(store + "/dir");
        if (File.Exists(store + "/model")) model = File.ReadAllText(store + "/model");
        LoadSpeechSettings();
        LoadHistory();
        var root = new DockPanel { Background = C(Palette.Paper) };
        InstallWindowFrame(root);
        var foot = new DockPanel { Background = C(Palette.Panel), Height = 30 };
        DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
        count.Margin = new(18, 0, 24, 0); DockPanel.SetDock(count, Dock.Right); foot.Children.Add(count);
        status.Margin = new(22, 0, 0, 0); DockPanel.SetDock(status, Dock.Left); foot.Children.Add(status);
        InstallHistoryStatus(foot);
        SetupPerformance(foot);
        InstallHeader(root);
        scroll.Content = page; page.Margin = new(30, 26, 30, 24); root.Children.Add(FileDropArea());
        EnableNavigation();
        Closing += OnClosingRequested;
        Update(); Home(0);
    }
    Grid FileDropArea()
    {
        var icon = Glyph("\uE896", 19);
        var hint = T("松开以导入文件", 16, bold: true);
        icon.SetResourceReference(TextBlock.ForegroundProperty, "OnPrimary");
        hint.SetResourceReference(TextBlock.ForegroundProperty, "OnPrimary");
        var badge = new Border
        {
            Child = Row(icon, hint), CornerRadius = new(22), Padding = new(20, 11, 20, 11),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new(0, 0, 0, 22)
        };
        badge.SetResourceReference(Border.BackgroundProperty, "Primary");
        var tint = new Border { CornerRadius = new(13), Opacity = .08 };
        tint.SetResourceReference(Border.BackgroundProperty, "Accent");
        var overlay = new Border
        {
            IsHitTestVisible = false, Opacity = 0, Margin = new(7), CornerRadius = new(16),
            BorderThickness = new(3), Child = new Grid { Children = { tint, badge } }
        };
        overlay.SetResourceReference(Border.BorderBrushProperty, "Accent");

        bool active = false;
        void Highlight(bool show)
        {
            if (active == show) return;
            active = show;
            double target = show ? 1 : 0;
            double start = overlay.Opacity;
            overlay.Opacity = target;
            overlay.BeginAnimation(OpacityProperty, SystemParameters.ClientAreaAnimation
                ? new System.Windows.Media.Animation.DoubleAnimation(start, target, TimeSpan.FromMilliseconds(140))
                    { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop }
                : null);
        }

        AllowDrop = true;
        int generation = 0;
        void DragFile(object sender, DragEventArgs e)
        {
            generation++;
            bool accept = e.Data.GetDataPresent(DataFormats.FileDrop) && (e.AllowedEffects & DragDropEffects.Copy) != 0;
            Highlight(accept);
            e.Effects = accept ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }
        PreviewDragEnter += DragFile;
        PreviewDragOver += DragFile;
        PreviewDragLeave += (_, _) =>
        {
            // Crossing child controls also raises DragLeave followed by DragEnter.
            int pending = generation;
            Dispatcher.InvokeAsync(() => { if (pending == generation) Highlight(false); }, DispatcherPriority.Input);
        };
        PreviewDrop += (_, e) =>
        {
            Highlight(false);
            HandleDrop(e.Data, e.GetPosition(page).X);
            e.Handled = true;
        };
        return new Grid { Children = { scroll, overlay } };
    }
    void HandleDrop(IDataObject data, double x)
    {
        if (data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
        if (page.Tag is Action<string[], double> compare) compare(files, x);
        else Choose(files, screen >= 10 && screen < 10 + labels.Length ? screen - 10 : -1);
    }
    void Reset()
    {
        jsonImport = null; shortcut = null; timer.Stop(); timer = new() { Interval = TimeSpan.FromMilliseconds(150) }; player?.Close(); player = null;
        page.Children.Clear(); scroll.ScrollToTop();
    }
    void Home(int id)
    {
        StartPage(id);
        if (id == 5) { Records(); return; }
        if (id == 6) { Preferences(); return; }
        if (id == 0) Workbench();
        else ToolCatalog(id);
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
            try { if (id != 15 || jsonImport == null) Tool(15, null); jsonImport?.Invoke(files[0]); } catch (Exception e) { Note(e.Message); }
            return;
        }
        if (!files.All(File.Exists)) { Note("请选择文件"); return; }
        if (id == 22 && page.Tag is Action<string[]> replaceBatch) { replaceBatch(files); return; }
        if (id is 19 or 22) { Tool(id, files); return; }
        var ids = Enumerable.Range(0, 15).Where(i => i != 7 && i != 8).Where(i => files.All(f => File.Exists(f) && Allowed(i).Contains(Path.GetExtension(f).TrimStart('.').ToLowerInvariant()))).ToArray();
        if (ids.Length == 0 && id < 0) ids = [19, 22]; if (ids.Length == 0) { Note("没有适用于全部文件的工具，请按文件类型分批添加。"); return; }
        if (ids.Contains(id)) { Tool(id, files); return; }
        StartPage(FilePreviewScreen); FileSelection(files); ToolSections(ids.Union([19, 22]).ToArray(), files);
    }

}

