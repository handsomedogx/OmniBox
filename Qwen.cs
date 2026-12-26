using System.Text;
using Microsoft.Win32;
using System.Windows;

static class Qwen
{
    public const string Name = "Qwen3-ASR-1.7B";
    public static string Python(string store) => Path.Combine(store, "ai", "runtime", "Scripts", "python.exe");
    public static bool HasModel(string dir) => Path.IsPathFullyQualified(dir) &&
        new[] { "config.json", "model.safetensors.index.json", "preprocessor_config.json", "vocab.json", "merges.txt", "chat_template.json", "tokenizer_config.json", "model-00001-of-00002.safetensors", "model-00002-of-00002.safetensors" }
            .All(file => File.Exists(Path.Combine(dir, file)));

    public static async Task Run(Job job, string wav, string dst)
    {
        var cancel = Engine.StopToken;
        cancel.ThrowIfCancellationRequested();
        if (job.Ext != "txt") throw new Exception("Qwen 目前仅支持 TXT，请使用 Whisper 导出字幕。");
        if (!HasModel(job.Model) || !File.Exists(job.QwenPython)) throw new Exception("请在设置中检查 Qwen 模型和运行环境。");
        var start = new ProcessStartInfo(job.QwenPython) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8, RedirectStandardOutput = true
        };
        foreach (var arg in new[] { "-I", "-X", "utf8", Path.Combine(AppContext.BaseDirectory, "qwen_worker.py"), job.Model, wav, job.Lang, dst })
            start.ArgumentList.Add(arg);
        using var p = Process.Start(start)!;
        using var registration = Engine.StopProcessOnCancel(p, cancel);
        var errors = p.StandardError.ReadToEndAsync();
        async Task ReadProgress()
        {
            while (await p.StandardOutput.ReadLineAsync() is { } line)
            {
                if (!line.StartsWith("OMNIBOX_PROGRESS ")) continue;
                try {
                    using var json = System.Text.Json.JsonDocument.Parse(line["OMNIBOX_PROGRESS ".Length..]);
                    var root = json.RootElement;
                    Engine.Report(root.GetProperty("stage").GetString()!, root.GetProperty("fraction").ValueKind == System.Text.Json.JsonValueKind.Number ? root.GetProperty("fraction").GetDouble() : null, root.GetProperty("detail").GetString() ?? "");
                } catch (System.Text.Json.JsonException) { }
            }
        }
        var output = ReadProgress();
        await p.WaitForExitAsync();
        await output;
        var message = (await errors).Trim();
        cancel.ThrowIfCancellationRequested();
        if (p.ExitCode == 0) return;
        if (message.Contains("out of memory", StringComparison.OrdinalIgnoreCase)) throw new Exception("Qwen 内存或显存不足，请关闭其他占用资源的程序再试。");
        throw new Exception("Qwen 转写失败 · " + (message.Length == 0 ? $"进程退出码 {p.ExitCode}" : message.Split('\n')[^1]));
    }
}

partial class Box
{
    string qwenDir = "";
    bool useQwen;
    static bool HasRuntime => File.Exists(Qwen.Python(store)) && File.Exists(Path.Combine(store, "ai", "runtime", "Lib", "site-packages", "qwen_asr", "__init__.py"));
    bool QwenReady => Qwen.HasModel(qwenDir) && HasRuntime;
    void LoadSpeechSettings()
    {
        var path = Path.Combine(store, "qwen-model");
        qwenDir = File.Exists(path) ? File.ReadAllText(path) : Path.Combine(store, "ai", Qwen.Name);
        var choice = Path.Combine(store, "speech-engine");
        useQwen = File.Exists(choice) ? File.ReadAllText(choice) == "qwen" : !File.Exists(model) && QwenReady;
    }
    void SpeechOptions(Action refresh, System.Windows.Controls.StackPanel? source = null, System.Windows.Controls.StackPanel? options = null)
    {
        var engine = Choice("Whisper " + Qwen.Name);
        engine.SelectedIndex = useQwen ? 1 : 0;
        engine.SelectionChanged += (_, _) => {
            if (engine.SelectedIndex < 0) return;
            useQwen = engine.SelectedIndex == 1;
            File.WriteAllText(Path.Combine(store, "speech-engine"), useQwen ? "qwen" : "whisper");
            refresh();
        };
        var help = HelpText(useQwen ? "TXT  ·  优先使用 NVIDIA 显卡" : "TXT / SRT");
        if (source == null) Add(Row(T("识别引擎"), engine, help), 20);
        else { Place(source, engine); Place(source, help); }
        void Option(FrameworkElement item)
        {
            if (options == null) Add(item);
            else Place(options, item);
        }
        if (!useQwen) return;
        var state = T(Qwen.HasModel(qwenDir) ? "已找到模型" : "缺少模型", 13, Palette.Accent);
        state.ToolTip = qwenDir;
        Option(Row(B("选择模型文件夹", () => {
            var dialog = new OpenFolderDialog { Title = "选择 Qwen3-ASR-1.7B 模型目录" };
            if (dialog.ShowDialog() != true) return;
            if (!Qwen.HasModel(dialog.FolderName)) { Note("请选取含配置、分词器和两个 safetensors 权重分片的完整模型目录。"); return; }
            qwenDir = dialog.FolderName;
            File.WriteAllText(Path.Combine(store, "qwen-model"), qwenDir);
            refresh();
        }), state, T(HasRuntime ? "已找到运行环境" : "缺少运行环境", 13)));
        if (!QwenReady)
        {
            Option(Row(B("安装 Qwen 组件", () => InstallQwen(refresh))));
            Option(HelpText("需先安装 uv，模型约 4.70 GB，另需运行环境。"));
        }
    }
}
partial class Box
{
    CancellationTokenSource? qwenInstall;
    async void InstallQwen(Action refresh)
    {
        if (qwenInstall != null) { Note("Qwen 组件正在安装。"); return; }
        var uv = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "uv.exe");
        if (!File.Exists(uv)) uv = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(Path.IsPathFullyQualified).Select(d => Path.Combine(d, "uv.exe")).FirstOrDefault(File.Exists);
        if (uv == null) { Note("请先安装 uv，然后重新打开 OmniBox。可在终端运行 winget install astral-sh.uv"); return; }
        var runtimeOnly = Qwen.HasModel(qwenDir);
        if (MessageBox.Show((runtimeOnly ? "复用已选模型。" : "从 ModelScope 下载约 4.70 GB 模型。") + "将通过 uv 安装独立 Python 环境及 PyTorch CUDA 等依赖。建议预留 20 GB 空间。继续吗？", "安装 Qwen 组件", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        var token = timer;
        using var install = qwenInstall = new CancellationTokenSource();
        try {
            var script = Path.Combine(AppContext.BaseDirectory, "qwen_install.py");
            var start = new ProcessStartInfo(uv) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
            foreach (var arg in new[] { "run", "--no-project", "--python", "3.12", "python", "-I", script }) start.ArgumentList.Add(arg);
            if (runtimeOnly) start.ArgumentList.Add("--runtime-only");
            using var p = Process.Start(start)!;
            using var registration = Engine.StopProcessOnCancel(p, install.Token);
            await p.WaitForExitAsync();
            install.Token.ThrowIfCancellationRequested();
            if (p.ExitCode != 0) throw new Exception($"安装失败，退出码 {p.ExitCode}。请检查网络与磁盘空间，或在终端运行以下命令查看详情。\nuv run --no-project --python 3.12 python -I \"{script}\"{(runtimeOnly ? " --runtime-only" : "")}");
            if (!runtimeOnly) {
                qwenDir = Path.Combine(store, "ai", Qwen.Name);
                File.WriteAllText(Path.Combine(store, "qwen-model"), qwenDir);
            }
            if (token == timer) refresh();
            Note("Qwen 组件安装完成。");
        } catch (OperationCanceledException) when (install.IsCancellationRequested) { }
        catch (Exception e) { Note(e.Message); }
        finally { qwenInstall = null; }
    }
}

partial class Box
{
    async Task CheckQwen(string source)
    {
        string report = Path.Combine(source, "qwen-check.txt"); var choice = Path.Combine(store, "speech-engine"); var previous = File.Exists(choice) ? File.ReadAllText(choice) : null;
        try {
            dir = source; var sample = Path.Combine(source, "q16.wav");
            Tool(6, [sample]);
            if (!useQwen || !QwenReady) throw new Exception("Qwen 默认配置不可用");
            var formats = FindControls<System.Windows.Controls.ComboBox>(page).ToArray();
            if (!formats.Any(c => c.Items.Count == 1 && c.SelectedItem?.ToString() == "TXT")) throw new Exception("Qwen 格式列表");
            var stages = new List<TaskProgress>();
            var result = await Engine.ExecuteTracked(new Job(6, sample, source, "txt", Model: qwenDir, QwenPython: Qwen.Python(store)), p => stages.Add(p));
            if (!stages.Any(p => p.Stage == "加载 Qwen 模型") || !stages.Any(p => p.Stage == "语音识别" && p.Fraction > 0)) throw new Exception("Qwen 进度未回传 " + System.Text.Json.JsonSerializer.Serialize(stages));
            var text = File.ReadAllText(result);
            if (!text.Contains("本地工具箱") || !text.Contains("语音识别")) throw new Exception(text);
            if (Directory.GetFiles(source, "omni-*.wav").Length > 0) throw new Exception("临时 WAV 未清理");
            formats.First().SelectedIndex = 0;
            if (useQwen || FindControls<System.Windows.Controls.Button>(page).All(b => b.Content?.ToString() != "选择本地模型")) throw new Exception("Whisper 切换");
            useQwen = true; Tool(6, [sample]);
            Navigate(false);
            if (FindControls<System.Windows.Controls.ComboBox>(page).First().SelectedIndex != 1) throw new Exception("返回后引擎错误");
            File.WriteAllText(report, "PASS Qwen UI / Engine / TXT / Whisper switch / navigation / temp cleanup\n" + result + "\n" + text);
        } catch (Exception e) { File.WriteAllText(report, "FAIL " + e); }
        finally { if (previous == null) File.Delete(choice); else File.WriteAllText(choice, previous); Application.Current.Shutdown(); }
    }
}
