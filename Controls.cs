using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
partial class Box
{
    void Models(Action refresh)
    {
        Add(T("Whisper 语音模型", 17, bold: true), 26);
        Add(T("点击下方选项打开下载页，自行下载后选择本地文件。中文请使用多语言版。", 13, "#ADB4C5"));
        foreach (var (key, size, hint) in new[] { ("tiny", "77.7 MB", "轻量试用"), ("base", "148 MB", "日常短录音"), ("small", "488 MB", "推荐用于中文访谈"), ("medium", "1.53 GB", "复杂录音，耗时较长") })
        {
            Add(B($"ggml-{key}.bin      ·      {size}      ·      {hint}      ↗", () => Open($"https://huggingface.co/ggerganov/whisper.cpp/blob/main/ggml-{key}.bin")), 7);
        }
        Add(Row(B("选择本地模型", () =>
        {
            var d = new OpenFileDialog { Filter = "Whisper GGML|ggml-*.bin" };
            if (d.ShowDialog() != true) return;
            using var f = File.OpenRead(d.FileName);
            if (f.Length < 1024 || new BinaryReader(f).ReadUInt32() != 0x67676d6c || d.FileName.Contains(".en.")) { Note("请选择多语言版 Whisper GGML 文件"); return; }
            model = d.FileName; File.WriteAllText(store + "/model", model); refresh();
        }, "#5268D9"), T(File.Exists(model) ? Path.GetFileName(model) : "尚未配置模型")));
    }
    void OpenOutput(string? source = null)
    {
        if (dir.Length > 0) { Open(dir); return; }
        var file = source ?? history.FirstOrDefault(e => e.State == "已完成" && Directory.Exists(Path.GetDirectoryName(e.Result)))?.Result;
        if (file == null) { Note("默认保存到各自的源文件目录。完成任务后可在这里打开最近的输出目录。"); return; }
        Open(Path.GetDirectoryName(file)!);
    }
    void Folder(string[]? files = null)
    {
        var path = T("", 13, "#ABB4C9");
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
        Add(Row(T("输出位置", 15, bold: true), B("源文件目录", () => SetFolder("")), B("自定义文件夹", () =>
        {
            var d = new OpenFolderDialog();
            if (d.ShowDialog() == true) SetFolder(d.FolderName);
        }), B("打开目录", () => OpenOutput(files?.FirstOrDefault()))), 20); Add(path, 7);
    }
    static ComboBox Choice(string s) => new() { Background = C("#252936"), Foreground = C("#F0F2FF"), ItemsSource = s.Split(' '), SelectedIndex = 0, MinWidth = 120 };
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
    }
    void Save()
    {
        try { File.WriteAllText(store + "/tasks.json", JsonSerializer.Serialize(history.Take(150))); } catch (IOException) { }
    }
    static string NameOf(Job j) => labels[j.Tool] + (j.IconSize > 0 ? $" {j.IconSize}px" : "") + "   ·   " + Path.GetFileName(j.File);
    async void ProcessQueue()
    {
        if (current != null) { Update(); return; }
        while (queue.TryDequeue(out var job))
        {
            current = job; Update();
            var name = $"{DateTime.Now:MM-dd HH:mm}   " + NameOf(job);
            try { var result = await Task.Run(() => Engine.Execute(job)); history.Insert(0, new(name, "已完成", result)); }
            catch (Exception ex) { history.Insert(0, new(name, "失败", ex.Message)); }
            Save();
        }
        current = null; Update();
    }
    void Records()
    {
        Head("任务记录", "任务按顺序在本机运行，点击已完成的任务可打开所在目录。");
        if (current != null) Add(T("处理中    " + NameOf(current), 15, "#B7C7FF"));
        foreach (var j in queue) Add(T("等待中    " + NameOf(j)));
        if (history.Count == 0 && current == null) Add(T("暂无任务", 14, "#ADB4C5"), 36);
        if (history.Count > 0) Add(Row(B("清空记录", () => { history.Clear(); Save(); Home(5); })));
        foreach (var e in history)
        {
            var p = new StackPanel();
            p.Children.Add(T(e.State + "    " + e.Name, 14, e.State == "失败" ? "#FF9988" : "#75DABC"));
            p.Children.Add(T(e.Result.Split('\n')[0], 12, "#A5AEC4"));
            var b = B(p, () => { if (e.State == "已完成") Open(Path.GetDirectoryName(e.Result)!); else Note(e.Result); }, "#1B1E28");
            b.ToolTip = e.Result; Add(b, 10);
        }
    }
}





