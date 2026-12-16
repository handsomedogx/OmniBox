using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;
partial class Box
{
    static Job ImagePdfJob(string[] files, string output)
    {
        // Navigation retains the reorderable list. A submitted job owns its page order.
        var pages = files.ToArray();
        return new Job(14, pages[0], output, "pdf", Pages: pages);
    }

    static Border ToolMark(int id)
    {
        const double size = 38;
        var mark = new Border
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center
        };
        mark.SetResourceReference(Border.BackgroundProperty, ArtworkKey(id) + "Brush");
        RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality);
        return mark;
    }

    static StackPanel ToolHeading(int id, string? hint = null)
    {
        var caption = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        caption.Children.Add(T(labels[id], 24, bold: true));
        if (hint != null)
        {
            var description = T(hint, 13, Palette.Muted);
            description.Margin = new(0, 4, 0, 0);
            caption.Children.Add(description);
        }
        return Row(ToolMark(id), caption);
    }

    async void Tool(int id, string[]? files, RenameRule? initialRule = null)
    {
        if (screen == 10 + id && editorChanges.ContainsKey(screen)) return;
        StartPage(10 + id);
        if (ResumeEditor()) return;
        var pageToken = timer;
        try
        {
            if (files != null && id is 0 or 1 or 11) { rebuildView = () => Tool(id, files); await Edit(id, files); if (pageToken == timer) rebuildView = null; return; }
            if (id == 21) { ComparePage(); return; }
            if (id == CurrencyTool) { CurrencyPage(); return; }
            if (id == 24) { CodexPage(); return; }
            if (id == 23) { PromptPage(); return; }
            if (id == 15) { JsonPage(); return; }
            if (id >= 15 && id <= 21) { Developer(id, files); return; }
            if (id == 22) { Rename(files, initialRule); return; }
            if (id != 10 || files == null) Add(ToolHeading(id, hints[id]), 0);
            if (id == 6)
            {
                void Refresh() { screen = -1; Tool(id, files); }
                rebuildView = Refresh;
                if (useQwen ? !QwenReady : !File.Exists(model)) { Models(Refresh, split: true); return; }
                SpeechOptions(Refresh);
            }
            if (files == null) { FileStart(id); return; }
            StackPanel? source = null, settings = null;
            void Option(FrameworkElement child, int gap = 14)
            {
                if (settings == null) Add(child, gap);
                else Place(settings, child, gap);
            }
            var name = T(Path.GetFileName(files[0]), 14, Palette.Accent); name.ToolTip = string.Join("\n", files);
            if (id == 10)
            {
                var header = new DockPanel();
                var change = B("重新选择", () => Pick(id)); DockPanel.SetDock(change, Dock.Right); header.Children.Add(change);
                var title = ToolHeading(id); title.Margin = new(0, 0, 16, 0); header.Children.Add(title); header.Children.Add(name);
                Add(header, 0);
                if (files.Length > 1) Add(T($"共 {files.Length} 张  ·  预览首图，其余图片按相同比例裁剪", 13, Palette.Muted), 4);
            }
            else
            {
                (source, settings) = ToolPanes("源文件", "输出设置", .46);
                Place(source, Row(B("重新选择", () => Pick(id)), T($"共 {files.Length} 个文件")));
                if (id != 14) ShowSources(source, files, id is 3 or 4 or 9);
            }
            bool Video(string path) => Allowed(0).Contains(Path.GetExtension(path).TrimStart('.').ToLowerInvariant());
            bool video = id == 12 && files.Any(Video);
            if (video && !files.All(Video)) throw new Exception("音量调整请将视频和音频分批添加");
            var fmt = Choice(id == 6 && useQwen ? "TXT" : video ? "MP4" : formats[id].ToUpperInvariant());
            var lang = Choice("中文 自动检测 英语 日语");
            var dpi = Choice("150 96 200 300");
            var quality = new Slider { Minimum = 10, Maximum = 100, Value = 80, Width = 230 };
            var volume = new Slider { Minimum = 0, Maximum = 400, Value = 100, Width = 192, TickFrequency = 1, IsSnapToTickEnabled = true };
            Func<string> filter = () => "";
            if (id == 10)
            {
                rebuildView = () => Tool(id, files); filter = await Crop(files[0]);
                if (pageToken != timer) return; rebuildView = null;
            }
            var iconMode = Choice("合并为多尺寸图标 按尺寸分别导出");
            if (id == 9)
            {
                var expected = T("", 14, Palette.Accent);
                void CountIcons() => expected.Text = iconMode.SelectedIndex == 0 ? $"{files.Length} 张图片 → {files.Length} 个 ICO，每个文件内含 7 种尺寸" : $"{files.Length} 张图片 × 7 种尺寸 → {files.Length * 7} 个独立 ICO 文件";
                iconMode.SelectionChanged += (_, _) => CountIcons(); CountIcons();
                Option(Row(T("生成方式"), iconMode)); expected.TextWrapping = TextWrapping.Wrap; Option(expected);
                Option(HelpText("16、24、32、48、64、128、256 像素  ·  非方形图片自动补透明边。"));
            }
            if (id == 12)
            {
                var val = T("100%"); volume.ValueChanged += (_, _) => val.Text = $"{volume.Value:0}%";
                Option(Row(T("音量"), volume, val, B("重置", () => volume.Value = 100)));
                Option(HelpText("0% 静音，100% 保持原音量。过度放大可能造成失真。"));
            }
            if (id == 13) { Option(Row(T("分辨率 DPI"), dpi)); Option(HelpText("每个 PDF 单独创建文件夹，按页码保存。")); }
            if (id == 14)
            {
                files = files.ToArray();
                var list = new ListBox { Height = 225 };
                void Show(int i) { list.ItemsSource = files.Select((f, n) => $"{n + 1}    {f}").ToArray(); list.SelectedIndex = i; list.ScrollIntoView(list.SelectedItem); }
                void Move(int step) { int i = list.SelectedIndex, k = i + step; if (i < 0 || k < 0 || k >= files.Length) return; (files[i], files[k]) = (files[k], files[i]); Show(k); }
                Place(source!, list); Show(0);
                Place(source!, Row(B("上移", () => Move(-1)), B("下移", () => Move(1))));
                Place(source!, HelpText("按列表顺序合并，默认存到首张图片所在目录。"));
            }
            Option(Row(T("输出格式"), fmt));
            if (id == 6) { Option(Row(T("语音语言"), lang)); Option(HelpText(useQwen ? Qwen.Name : Path.GetFileName(model))); }
            if (id is 3 or 4)
            {
                var value = T("80"); quality.ValueChanged += (_, _) => value.Text = ((int)quality.Value).ToString();
                var line = Row(T("图片质量"), quality, value); Option(line);
                void Toggle() => line.Visibility = fmt.SelectedItem.ToString() is "WEBP" or "JPG" ? Visibility.Visible : Visibility.Collapsed;
                fmt.SelectionChanged += (_, _) => Toggle(); Toggle();
            }
            Folder(files, settings);
            var start = B("开始处理", () =>
            {
                try
                {
                    var vf = filter();
                    if (id == 14) queue.Enqueue(ImagePdfJob(files, dir));
                    else
                    {
                        foreach (var file in files)
                            foreach (int size in id == 9 && iconMode.SelectedIndex == 1 ? Engine.IconSizes : new[] { 0 })
                                queue.Enqueue(new Job(id, file, dir, IconSize: size, Ext: fmt.SelectedItem.ToString()!.ToLowerInvariant(), Quality: (int)quality.Value, Lang: new[] { "zh", "auto", "en", "ja" }[lang.SelectedIndex], Model: id == 6 && useQwen ? qwenDir : model, QwenPython: id == 6 && useQwen ? Qwen.Python(store) : null, Filter: vf, Width: int.Parse(dpi.SelectedItem.ToString()!), Volume: (int)volume.Value));
                    }
                    Home(5); ProcessQueue();
                }
                catch (Exception ex) { Note(ex.Message); }
            }, "Primary", 32);
            start.HorizontalAlignment = HorizontalAlignment.Left;
            Option(start, 20);
        }
        catch (Exception e) { if (pageToken == timer) { Note(e.Message); Home(0); } }
    }
}
