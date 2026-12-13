using System.IO.Compression;
using System.Xml;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Box
{
    static async Task<BitmapImage> LoadFrame(string path, bool full = false)
    {
        string temp = Path.Combine(Path.GetTempPath(), $"omni-{Guid.NewGuid():N}.png");
        try
        {
            await Engine.PreviewImage(path, temp, full);
            return await Task.Run(() => Picture(File.ReadAllBytes(temp)));
        }
        finally { File.Delete(temp); }
    }
    static string Excerpt(string path, string ext)
    {
        if (ext == "docx")
        {
            using var archive = ZipFile.OpenRead(path);
            using var part = archive.GetEntry("word/document.xml")!.Open();
            using var reader = XmlReader.Create(part, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4000000 });
            var sb = new StringBuilder();
            while (sb.Length < 1200 && reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "t") sb.Append(reader.ReadString());
                if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "p") sb.AppendLine();
            }
            return sb.ToString().Trim();
        }
        using var text = File.OpenText(path); var buffer = new char[1200];
        return new string(buffer, 0, text.ReadBlock(buffer, 0, buffer.Length));
    }
    static BitmapImage FirstPage(string path)
    {
        using var stream = File.OpenRead(path);
        using var page = PDFtoImage.Conversion.ToImage(stream, options: new PDFtoImage.RenderOptions(Dpi: 70));
        using var png = page.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return Picture(png.ToArray());
    }
    void ToolSections(int[] available, string[] files)
    {
        (string title, int[] ids)[] sections = [
            ("图片处理",[3,4,10,9]),
            ("视频处理",[0,11]),
            ("音频处理",[1,2,12,6]),
            ("文档转换",[5,13,14]),
            ("文件工具",[22,19])
        ];
        foreach (var (title, ids) in sections)
        {
            var matching = ids.Where(available.Contains).ToArray();
            if (matching.Length == 0) continue;
            Add(T(title, 13, "#AFB9CF", true), 20);
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
            foreach (var id in matching)
            {
                var badge = new Border { Child = Glyph(icons[id], 16, colors[id]), Background = C("#20" + colors[id][1..]), Padding = new(8), CornerRadius = new(9) };
                var button = B(Row(badge, T(labels[id], 14, bold: true)), () => Tool(id, files), "#191B23", 12);
                button.Tag = id;
                button.ToolTip = hints[id];
                button.Height = 66;
                button.Margin = new(5, 0, 5, 0);
                button.BorderBrush = C("#2B2E39");
                grid.Children.Add(button);
            }
            Add(grid); grid.Margin = new(-5, 9, -5, 0);
        }
    }
    void FileSelection(string[] files)
    {
        var token = timer;
        int index = 0, version = 0;
        var top = new DockPanel();
        var change = B("重新选择", () => Pick(-1)); DockPanel.SetDock(change, Dock.Right); top.Children.Add(change); top.Children.Add(Row(T("选择处理方式", 23, bold: true), T(files.Length > 1 ? $"将处理全部 {files.Length} 个文件" : "", 13, "#AAB9D9"))); Add(top, 0);
        var layout = new Grid { Height = 210 };
        layout.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new() { Width = new(1.12, GridUnitType.Star) });
        var display = new Grid { Background = C("#0C0E14"), ClipToBounds = true, Margin = new(4) };
        layout.Children.Add(display);
        var panel = new StackPanel { Margin = new(18, 0, 15, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(panel, 1); layout.Children.Add(panel);
        var title = T("", 17, bold: true); var details = T("", 13, "#AAB9D9"); var location = T("", 12, "#A9B0C3");
        var extra = T("", 12, "#95A4BE");
        panel.Children.Add(title); panel.Children.Add(details); panel.Children.Add(location); panel.Children.Add(extra);
        details.Margin = new(0, 9, 0, 5); extra.Margin = new(0, 7, 0, 10);
        var controls = Row(); panel.Children.Add(controls);
        var counter = T("", 13);
        Button prev = null!, next = null!; prev = B("上一项", () => Show(index - 1), "#282B36", 8);
        next = B("下一项", () => Show(index + 1), "#282B36", 8);
        var remove = B("移除", () => Choose(files.Where((_, i) => i != index).ToArray(), -1), "#39303D", 8);
        remove.ToolTip = "只从本次选择中移除，不删除源文件";
        if (files.Length > 1) controls.Children.Add(Row(prev, counter, next, remove));
        Add(new Border { Child = layout, CornerRadius = new(12), Background = C("#191C25"), BorderBrush = C("#2B303D"), BorderThickness = new(1), Padding = new(6) }, 13);

        void Caption(string text)
        {
            display.Children.Clear();
            var msg = T(text, 13, "#AEBAD4"); msg.HorizontalAlignment = HorizontalAlignment.Center; msg.TextWrapping = TextWrapping.Wrap; msg.Margin = new(12); display.Children.Add(msg);
        }
        async void Show(int i)
        {
            if (i < 0 || i >= files.Length) return;
            int request = ++version; index = i;
            bool Current() => version == request && timer == token;
            player?.Close(); player = null;
            string path = files[i], ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            prev.IsEnabled = i > 0; next.IsEnabled = i + 1 < files.Length; prev.Opacity = prev.IsEnabled ? 1 : .4; next.Opacity = next.IsEnabled ? 1 : .4;
            counter.Text = $"{i + 1} / {files.Length}";
            title.Text = Path.GetFileName(path); title.ToolTip = path;
            location.Text = Path.GetDirectoryName(path); location.ToolTip = path;
            details.Text = ext.ToUpperInvariant(); extra.Text = ""; extra.ToolTip = null;
            Caption("正在读取预览…");
            try
            {
                var info = new FileInfo(path); long bytes = info.Length;
                details.Text += "   ·   " + (bytes >= 1048576 ? $"{bytes / 1048576.0:0.##} MB" : $"{bytes / 1024.0:0.##} KB") + $"   ·   {info.LastWriteTime:yyyy-MM-dd HH:mm}";
                bool audio = Allowed(1).Contains(ext), video = Allowed(0).Contains(ext);
                if (audio || video)
                {
                    var data = await Engine.Probe(path); if (!Current()) return;
                    extra.Text = (audio ? "音频" : "视频") + "时长   " + Clock(data.duration);
                    if (video)
                    {
                        var poster = await LoadFrame(path); if (!Current()) return;
                        display.Children.Clear(); display.Children.Add(new Image { Source = poster });
                    }
                    else Caption("♫   " + Clock(data.duration));
                    var media = player = new MediaElement { LoadedBehavior = MediaState.Manual, Stretch = Stretch.Uniform, Visibility = Visibility.Hidden };
                    display.Children.Add(media);
                    bool playing = false; Button play = null!;
                    play = B("▶  播放", () =>
                    {
                        if (playing) { media.Pause(); play.Content = "▶  继续"; }
                        else
                        {
                            if (media.Source == null) media.Source = new Uri(path);
                            if (video) media.Visibility = Visibility.Visible;
                            media.Play(); play.Content = "Ⅱ  暂停";
                        }
                        playing = !playing;
                    }, "#364B88", 10);
                    play.VerticalAlignment = VerticalAlignment.Bottom; play.HorizontalAlignment = HorizontalAlignment.Left; play.Margin = new(8); play.Padding = new(10, 5, 10, 5);
                    display.Children.Add(play);
                    media.MediaFailed += (_, _) => { if (Current()) { media.Visibility = Visibility.Hidden; play.Visibility = Visibility.Collapsed; extra.Text = "系统不支持播放此格式"; } };
                    media.MediaEnded += (_, _) => { media.Stop(); playing = false; play.Content = "▶  重播"; };
                }
                else if (Allowed(3).Contains(ext) || ext is "pdf" or "gif" or "ico")
                {
                    var pic = ext == "pdf" ? await Task.Run(() => FirstPage(path)) : await LoadFrame(path);
                    if (!Current()) return;
                    display.Children.Clear(); display.Children.Add(new Image { Source = pic });
                    extra.Text = ext == "pdf" ? "PDF 首页" : ext == "gif" ? "动图首帧" : "图片预览";
                    if (ext != "pdf")
                    {
                        try { var size = (await Engine.FrameSize(path)).Trim(); if (Current() && size.Length > 0) extra.Text += "   ·   " + size.Replace("x", " × ") + " px"; } catch (Exception) { /* 尺寸信息不可用时保留预览 */ }
                    }
                }
                else if (ext is "docx" or "txt" or "md" or "csv" or "log" or "json" or "xml" or "srt")
                {
                    string text = await Task.Run(() => Excerpt(path, ext)); if (!Current()) return;
                    var sample = T(text, 13, "#D4DEF2"); sample.TextWrapping = TextWrapping.Wrap; sample.Margin = new(12); sample.VerticalAlignment = VerticalAlignment.Top;
                    display.Children.Clear(); display.Children.Add(new ScrollViewer { Content = sample, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                    extra.Text = "正文节选";
                }
                else Caption("暂不支持内容预览");
            }
            catch (Exception ex) { if (Current()) { Caption("无法读取预览，请核对文件"); extra.Text = "预览不可用"; extra.ToolTip = ex.Message; } }
        }
        resumeView = () => Show(index);
        Show(0);
    }
}




