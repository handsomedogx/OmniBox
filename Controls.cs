using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
partial class Box
{
    void Models(Action refresh, bool split = false)
    {
        StackPanel? engine = null, options = null;
        if (split) (engine, options) = ToolPanes("识别引擎", "模型配置", .42);
        void Option(FrameworkElement child, int gap = 14)
        {
            if (options == null) Add(child, gap);
            else Place(options, child, gap);
        }
        SpeechOptions(refresh, engine, options);
        if (useQwen) return;
        Option(T("Whisper 语音模型", 17, bold: true), split ? 14 : 26);
        Option(HelpText("点击下方选项打开下载页，自行下载后选择本地文件。中文请使用多语言版。"));
        foreach (var (key, size, hint) in new[] { ("tiny", "77.7 MB", "轻量试用"), ("base", "148 MB", "日常短录音"), ("small", "488 MB", "推荐用于中文访谈"), ("medium", "1.53 GB", "复杂录音，耗时较长") })
        {
            Option(B($"ggml-{key}.bin      ·      {size}      ·      {hint}      ↗", () => Open($"https://huggingface.co/ggerganov/whisper.cpp/blob/main/ggml-{key}.bin")), 7);
        }
        Option(Row(B("选择本地模型", () =>
        {
            var d = new OpenFileDialog { Filter = "Whisper GGML|ggml-*.bin" };
            if (d.ShowDialog() != true) return;
            using var f = File.OpenRead(d.FileName);
            if (f.Length < 1024 || new BinaryReader(f).ReadUInt32() != 0x67676d6c || d.FileName.Contains(".en.")) { Note("请选择多语言版 Whisper GGML 文件"); return; }
            model = d.FileName; File.WriteAllText(store + "/model", model); refresh();
        }, "Primary"), T(File.Exists(model) ? Path.GetFileName(model) : "尚未配置模型")));
    }
    void OpenOutput(string? source = null)
    {
        if (dir.Length > 0) { Open(dir); return; }
        var file = source ?? history.FirstOrDefault(e => e.State == "已完成" && Directory.Exists(Path.GetDirectoryName(e.Result)))?.Result;
        if (file == null) { Note("默认保存到各自的源文件目录。完成任务后可在这里打开最近的输出目录。"); return; }
        Open(Path.GetDirectoryName(file)!);
    }
    void Folder(string[]? files = null, StackPanel? host = null)
    {
        var path = T("", 13, Palette.Muted);
        void Refresh()
        {
            path.Text = dir.Length > 0 ? dir : files?.Length == 1 ? "源文件目录  ·  " + Path.GetDirectoryName(files[0]) : "保存到各自的源文件目录";
            path.ToolTip = path.Text;
        }
        void SetFolder(string value)
        {
            File.WriteAllText(store + "/dir", value);
            dir = value;
            Refresh();
        }
        resumeView += Refresh;
        Refresh();
        var actions = Row(B("源文件目录", () => SetFolder("")), B("自定义文件夹", () =>
        {
            var d = new OpenFolderDialog();
            if (d.ShowDialog() == true) SetFolder(d.FolderName);
        }), B("打开目录", () => OpenOutput(files?.FirstOrDefault())));
        var heading = T("输出位置", 15, bold: true);
        if (host == null) { Add(Row(heading, actions), 20); Add(path, 7); }
        else
        {
            foreach (Button button in actions.Children) button.Padding = new(8, 8, 8, 8);
            Place(host, heading, 20);
            Place(host, actions, 9);
            Place(host, path, 7);
        }
    }
    static ComboBox Choice(string s) => new() { ItemsSource = s.Split(' '), SelectedIndex = 0, MinWidth = 120 };
    static double Seconds(string input)
    {
        var parts = input.Trim().Split(':');
        if (parts.Length > 3) throw new Exception("请输入秒数或 时:分:秒");
        double time = 0;
        foreach (var part in parts)
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v) || v < 0) throw new Exception("请输入有效的时间");
            time = time * 60 + v;
        }
        return time;
    }
    void Update()
    {
        status.Text = current != null ? "●    正在本地处理" : "●    本地模式";
        count.Text = "任务队列    " + (queue.Count + (current == null ? 0 : 1));
        if (screen == 5) Home(5);
        else if (screen == 0) refreshRecentTasks?.Invoke();
    }
}
