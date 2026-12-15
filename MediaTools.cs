using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;
partial class Box
{
    async void Tool(int id, string[]? files)
    {
        StartPage(10 + id);
        var pageToken = timer;
        try
        {
            if (files != null && id is 0 or 1 or 11) { rebuildView = () => Tool(id, files); await Edit(id, files); if (pageToken == timer) rebuildView = null; return; }
            if (id == 21) { ComparePage(); return; }
            if (id == CurrencyTool) { CurrencyPage(); return; }
            if (id == 24) { CodexPage(); return; }
            if (id == 23) { PromptPage(); return; }
            if (id != 10 || files == null) Head(labels[id], id == 15 ? JsonHint : hints[id]); if (id == 15) { JsonPage(); return; }
            if (id >= 15 && id <= 21) { Developer(id, files); return; }
            if (id == 6)
            {
                void Refresh() { screen = -1; Tool(id, files); }
                rebuildView = Refresh;
                if (useQwen ? !QwenReady : !File.Exists(model)) { Models(Refresh); return; }
                SpeechOptions(Refresh);
            }
            if (files == null) { DropBox(id); return; }
            if (id == 22) { Rename(files); return; }
            if (id != 10) Add(Row(B("重新选择", () => Pick(id)), T($"共 {files.Length} 个文件")));
            var name = T(Path.GetFileName(files[0]), 14, "#ABBFFF"); name.ToolTip = string.Join("\n", files);
            if (id == 10)
            {
                var header = new DockPanel();
                var change = B("重新选择", () => Pick(id)); DockPanel.SetDock(change, Dock.Right); header.Children.Add(change);
                var title = T(labels[id], 23, bold: true); title.Margin = new(0, 0, 16, 0); header.Children.Add(title); header.Children.Add(name);
                Add(header, 0);
                if (files.Length > 1) Add(T($"共 {files.Length} 张  ·  预览首图，其余图片按相同比例裁剪", 13, "#AAB6CB"), 4);
            }
            else Add(name, 8);
            bool Video(string path) => Allowed(0).Contains(Path.GetExtension(path).TrimStart('.').ToLowerInvariant());
            bool video = id == 12 && files.Any(Video);
            if (video && !files.All(Video)) throw new Exception("音量调整请将视频和音频分批添加");
            var fmt = Choice(id == 6 && useQwen ? "TXT" : video ? "MP4" : formats[id].ToUpperInvariant());
            var lang = Choice("中文 自动检测 英语 日语");
            var dpi = Choice("150 96 200 300");
            var quality = new Slider { Minimum = 10, Maximum = 100, Value = 80, Width = 230 };
            var volume = new Slider { Minimum = 0, Maximum = 400, Value = 100, Width = 300, TickFrequency = 1, IsSnapToTickEnabled = true };
            Func<string> filter = () => "";
            if (id == 10)
            {
                rebuildView = () => Tool(id, files); filter = await Crop(files[0]);
                if (pageToken != timer) return; rebuildView = null;
            }
            var iconMode = Choice("合并为多尺寸图标 按尺寸分别导出");
            if (id == 9)
            {
                var expected = T("", 14, "#91B6FF");
                void CountIcons() => expected.Text = iconMode.SelectedIndex == 0 ? $"{files.Length} 张图片 → {files.Length} 个 ICO，每个文件内含 7 种尺寸" : $"{files.Length} 张图片 × 7 种尺寸 → {files.Length * 7} 个独立 ICO 文件";
                iconMode.SelectionChanged += (_, _) => CountIcons(); CountIcons();
                Add(Row(T("生成方式"), iconMode)); Add(expected);
                Add(T("16、24、32、48、64、128、256 像素  ·  非方形图片自动补透明边。", 13));
            }
            if (id == 12)
            {
                var val = T("100%"); volume.ValueChanged += (_, _) => val.Text = $"{volume.Value:0}%";
                Add(Row(T("音量"), volume, val, B("重置", () => volume.Value = 100)));
                Add(T("0% 静音，100% 保持原音量。过度放大可能造成失真。", 13, "#B2BCD1"));
            }
            if (id == 13) { Add(Row(T("分辨率 DPI"), dpi)); Add(T("每个 PDF 单独创建文件夹，按页码保存。")); }
            if (id == 14)
            {
                files = files.ToArray();
                var list = new ListBox { Height = 175 };
                void Show(int i) { list.ItemsSource = files.Select((f, n) => $"{n + 1}    {f}").ToArray(); list.SelectedIndex = i; list.ScrollIntoView(list.SelectedItem); }
                void Move(int step) { int i = list.SelectedIndex, k = i + step; if (i < 0 || k < 0 || k >= files.Length) return; (files[i], files[k]) = (files[k], files[i]); Show(k); }
                Add(list); Show(0); Add(Row(B("上移", () => Move(-1)), B("下移", () => Move(1)), T("按列表顺序合并，默认存到首张图片所在目录。", 12)));
            }
            Add(Row(T("输出格式"), fmt));
            if (id == 6) Add(Row(T("语音语言"), lang, T(useQwen ? Qwen.Name : Path.GetFileName(model), 12, "#ABB4C9")));
            if (id is 3 or 4)
            {
                var value = T("80"); quality.ValueChanged += (_, _) => value.Text = ((int)quality.Value).ToString();
                var line = Row(T("图片质量"), quality, value); Add(line);
                void Toggle() => line.Visibility = fmt.SelectedItem.ToString() is "WEBP" or "JPG" ? Visibility.Visible : Visibility.Collapsed;
                fmt.SelectionChanged += (_, _) => Toggle(); Toggle();
            }
            Folder(files);
            Add(B("    开始处理    ", () =>
            {
                try
                {
                    var vf = filter();
                    foreach (var file in files.Take(id == 14 ? 1 : files.Length))
                        foreach (int size in id == 9 && iconMode.SelectedIndex == 1 ? Engine.IconSizes : new[] { 0 })
                            queue.Enqueue(new Job(id, file, dir, IconSize: size, Ext: fmt.SelectedItem.ToString()!.ToLowerInvariant(), Quality: (int)quality.Value, Lang: new[] { "zh", "auto", "en", "ja" }[lang.SelectedIndex], Model: id == 6 && useQwen ? qwenDir : model, QwenPython: id == 6 && useQwen ? Qwen.Python(store) : null, Pages: id == 14 ? files : null, Filter: vf, Width: int.Parse(dpi.SelectedItem.ToString()!), Volume: (int)volume.Value));
                    Home(5); ProcessQueue();
                }
                catch (Exception ex) { Note(ex.Message); }
            }, "#5268D9"), 20);
        }
        catch (Exception e) { if (pageToken == timer) { Note(e.Message); Home(0); } }
    }
}








