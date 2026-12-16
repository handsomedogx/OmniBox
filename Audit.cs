using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
partial class Box
{
    static IEnumerable<T> FindControls<T>(DependencyObject root)
    {
        if (root is T match) yield return match;
        foreach (var obj in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var child in FindControls<T>(obj)) yield return child;
    }
    async Task CheckInline(string dir)
    {
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        var tree = FindControls<TreeView>(page).Single();
        TreeViewItem Root() => (TreeViewItem)tree.Items[0];
        StackPanel RowAt(TreeViewItem item) => (StackPanel)item.Header;
        TreeViewItem Child(TreeViewItem item, int i) => (TreeViewItem)item.Items[i];
        void Tap(TreeViewItem item, string name) => FindControls<Button>(RowAt(item)).First(b => b.Content?.ToString() == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TextBox[] Inputs(TreeViewItem item) => FindControls<TextBox>(RowAt(item)).ToArray();
        var demo = FindControls<Button>(page).Single(b => b.Content.ToString() == "示例");
        Check(demo.IsVisible, "空状态缺少示例");
        demo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(400); UpdateLayout();
        Check(!demo.IsVisible, "示例未隐藏");
        var original = jsonDraft;
        var first = Child(Root(), 0);
        var header = RowAt(first);
        Check(!FindControls<Button>(header).First().IsVisible, "操作按钮未隐藏");
        header.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = MouseEnterEvent });
        Check(FindControls<Button>(header).All(b => b.IsVisible), "悬停操作不可见");
        var savedCopy = copyJson; var savedPaste = pasteJson; string buffer = "";
        try
        {
            copyJson = value => buffer = value; pasteJson = () => buffer;
            Tap(first, "复制"); Check(buffer == "\"OmniBox\"", "复制内容错误");
            var dest = Child(Root(), 1); Tap(dest, "粘贴");
            Check(Inputs(dest)[1].Text == buffer && jsonDraft == original, "粘贴预览");
            Tap(dest, "×"); Check(jsonDraft == original, "粘贴取消");
            Tap(dest, "粘贴"); Tap(dest, "✓"); Check(jsonDraft.Contains("\"本地运行\": \"OmniBox\""), "粘贴提交");
            FindControls<TextEditor>(page).Single().Undo(); await Task.Delay(400);
            Check(jsonDraft == original, "粘贴撤销");
        }
        finally { copyJson = savedCopy; pasteJson = savedPaste; }
        Tap(Root(), "＋"); await Task.Delay(100);
        var draft = Child(Root(), 5);
        var fields = Inputs(draft);
        Check(fields.Length == 2, "对象编辑框");
        fields[0].Text = "应用"; fields[1].Text = "abc"; Tap(draft, "✓");
        Check(jsonDraft == original, "重复字段覆盖");
        fields[0].Text = "测试"; Tap(draft, "✓");
        Check(jsonDraft.Contains("\"测试\": \"abc\""), "字段未保存");
        var added = Child(Root(), 5);
        added.IsSelected = true;
        added.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), 0, System.Windows.Input.Key.F2) { RoutedEvent = KeyDownEvent });
        Inputs(added)[1].Text = "123"; Tap(added, "✓");
        Check(jsonDraft.Contains("\"测试\": 123"), "编辑值失败");
        Tap(Child(Root(), 5), "删除");
        Check(!jsonDraft.Contains("\"测试\""), "删除失败");
        FindControls<TextEditor>(page).Single().Undo(); await Task.Delay(350);
        Check(jsonDraft.Contains("\"测试\": 123"), "撤销失败");
        var array = Child(Root(), 3); Tap(array, "＋"); var elem = Child(array, 2);
        Check(Inputs(elem).Length == 1, "数组编辑框"); Inputs(elem)[0].Text = "false"; Tap(elem, "✓");
        Check(jsonDraft.Contains("false"), "数组新增失败");
        var prior = jsonDraft;
        Tap(Child(Root(), 2), "＋"); var sub = Child(Child(Root(), 2), 2); await Task.Delay(120); UpdateLayout();
        var bmp = new RenderTargetBitmap((int)((FrameworkElement)Content).ActualWidth, (int)((FrameworkElement)Content).ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render((Visual)Content);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
        using (var f = File.Create(Path.Combine(dir, "inline.png"))) png.Save(f);
        Tap(sub, "×"); Check(jsonDraft == prior, "取消失败");
    }

    async Task Audit(string source)
    {
        dir = store;
        string log = Path.Combine(store, "audit.log");
        void Record(string line) => File.AppendAllText(log, line + Environment.NewLine);
        void Assert(bool test, string info) { if (!test) throw new Exception(info); }
        string Copy(string file, string name)
        {
            var dest = Path.Combine(store, name); File.Copy(Path.Combine(source, file), dest); return dest;
        }
        var pic = Copy("test.png", "测试 甲.png"); var pic2 = Path.Combine(store, "乙.png");
        using (var bitmap = new SkiaSharp.SKBitmap(180, 320)) { bitmap.Erase(SkiaSharp.SKColors.Coral); using var stream = File.Create(pic2); bitmap.Encode(stream, SkiaSharp.SKEncodedImageFormat.Png, 100); }
        var video = Copy("portrait.mp4", "竖屏.mp4"); var audio = Copy("test.wav", "录音.wav");
        var doc = Copy("test.docx", "文档.docx");
        T[] All<T>() => FindControls<T>(page).ToArray();
        Button? Btn(string name) => All<Button>().FirstOrDefault(b => b.Content?.ToString()?.Trim() == name);
        void Click(string name) => (Btn(name) ?? throw new Exception("未找到 " + name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Wait(Func<bool> done, int limit = 600)
        {
            for (int i = 0; !done(); i++) { if (i >= limit) throw new TimeoutException(); await Task.Delay(50); }
        }
        async Task Test(string label, Func<Task> test)
        {
            try { await test(); Record("PASS " + label); } catch (Exception ex) { Record("FAIL " + label + " " + ex); }
        }
        async Task<string[]> RunUI(int id, string[] files, int count = 1, Action? setup = null)
        {
            var before = history.Count; Home(0); Choose(files, id);
            string button = id is 0 or 1 ? "导出文件" : id == 11 ? "导出 GIF" : "开始处理";
            await Wait(() => Btn(button) != null, 100); UpdateLayout(); setup?.Invoke(); Click(button);
            await Wait(() => current == null && queue.Count == 0, 1200);
            var added = history.Take(history.Count - before).ToArray();
            Assert(added.Length == count, "实际任务数 " + added.Length);
            foreach (var e in added) Assert(e.State == "已完成" && new FileInfo(e.Result).Length > 0, e.Result);
            return added.Select(e => e.Result).ToArray();
        }
        int[] Sizes(string path)
        {
            using var file = File.OpenRead(path);
            var dec = new IconBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            return dec.Frames.Select(f => f.PixelWidth == f.PixelHeight ? f.PixelWidth : -1).Order().ToArray();
        }
        async Task Duration(string p, double expected) => Assert(Math.Abs((await Engine.Probe(p)).duration - expected) < .09, p);
        await Test("ICO 合并 2 张 → 2 个文件，每个 7 帧", async () =>
        {
            foreach (var path in await RunUI(9, [pic, pic2], 2)) Assert(Sizes(path).SequenceEqual(Engine.IconSizes), path);
        });
        await Test("ICO 分开 2 张 → 14 个文件", async () =>
        {
            var paths = await RunUI(9, [pic, pic2], 14, () => All<ComboBox>()[0].SelectedIndex = 1);
            foreach (var path in paths) { var side = Sizes(path).Single(); Assert(path.Contains($"_{side}x{side}"), path); }
            Assert(paths.SelectMany(Sizes).Order().SequenceEqual(Engine.IconSizes.Concat(Engine.IconSizes).Order()), "尺寸错误");
        });
        await Test("视频剪辑", async () => await Duration((await RunUI(0, [video], 1, () => { All<TextBox>()[0].Text = "1"; All<TextBox>()[1].Text = "3"; }))[0], 2));
        await Test("音频删除区间", async () => await Duration((await RunUI(1, [audio], 1, () => { All<TextBox>()[0].Text = "1"; All<TextBox>()[1].Text = "2"; All<ComboBox>()[0].SelectedIndex = 1; All<ComboBox>()[1].SelectedIndex = 1; }))[0], (await Engine.Probe(audio)).duration - 1));
        foreach (var format in formats[2].Split(' ')) await Test("音频提取 " + format, async () =>
        {
            var output = (await RunUI(2, [video], 1, () => All<ComboBox>()[0].SelectedItem = format.ToUpperInvariant()))[0];
            Assert(output.EndsWith("." + format) && (await Engine.Probe(output)).audio, output); await Duration(output, 7);
        });
        foreach (int i in new[] { 3, 4 }) foreach (var format in formats[i].Split(' ')) await Test(labels[i] + " " + format, async () =>
        {
            var output = (await RunUI(i, [pic], 1, () => All<ComboBox>()[0].SelectedItem = format.ToUpperInvariant()))[0];
            Assert(output.EndsWith("." + format), output);
            using var decoded = SkiaSharp.SKBitmap.Decode(output);
            Assert(decoded.Width == 320 && decoded.Height == 180, "尺寸错误");
            if (i == 4) Assert(new FileInfo(output).Length < new FileInfo(pic).Length, "文件未变小");
        });
        await Test("Word 转 PDF", async () =>
        {
            var output = (await RunUI(5, [doc]))[0]; using var file = File.OpenRead(output); Assert(PDFtoImage.Conversion.GetPageCount(file) == 1, output);
        });
        await Test("ASR 无模型提示及四个型号入口", () =>
        {
            Tool(6, [audio]); Assert(Btn("选择本地模型") != null && All<Button>().Count(b => b.Content.ToString()!.StartsWith("ggml-")) == 4, "缺少入口");
            return Task.CompletedTask;
        });
        void Snapshot(string name)
        {
            UpdateLayout();
            var root = (FrameworkElement)Content;
            var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            using var f = File.Create(Path.Combine(store, name + ".png")); png.Save(f);
        }
        await Test("下拉框文字和箭头均可点击", async () =>
        {
            Tool(15, null);
            await Wait(() => All<ComboBox>().Length >= 2 && All<ComboBox>().All(c => c.ActualWidth > 0), 60);
            foreach (var combo in All<ComboBox>())
            {
                var button = (FrameworkElement)combo.Template.FindName("DropDownButton", combo);
                foreach (var x in new[] { 8, combo.ActualWidth / 2, combo.ActualWidth - 15 })
                {
                    var hit = combo.InputHitTest(new Point(x, combo.ActualHeight / 2));
                    Assert(hit is DependencyObject target && button.IsAncestorOf(target), $"下拉框点击区域缺失 x={x}");
                }
            }
        });
        await Test("按文件类型分组和卡片跳转", () =>
        {
            Home(0);
            foreach (var (file, expected) in new (string, int[])[] { (pic, [3, 4, 10, 9, 14, 22, 19]), (video, [0, 11, 2, 12, 6, 22, 19]), (audio, [1, 12, 6, 22, 19]), (doc, [5, 22, 19]) })
            {
                Choose([file], -1);
                Assert(All<Button>().Select(b => b.Tag).OfType<int>().SequenceEqual(expected), "卡片缺失或分组重复");
            }
            All<Button>().Single(b => Equals(b.Tag, 5)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(screen == 15 && Btn("开始处理") != null, "卡片跳转");
            return Task.CompletedTask;
        });
        await Test("文件预览、批量切换和移除", async () =>
        {
            Home(0); Choose([pic, pic2], -1);
            await Wait(() => All<Image>().Any(), 100); await Task.Delay(150); Snapshot("selection");
            Click("下一项"); await Wait(() => All<Image>().Any(i => i.Source.Height > i.Source.Width), 100);
            Click("移除"); await Wait(() => All<Image>().Any(i => i.Source.Width > i.Source.Height), 100);
            Assert(Btn("下一项") == null && File.Exists(pic2), "移除失败");
        });
        await Test("视频、音频、DOCX 预览", async () =>
        {
            Choose([video], -1); await Wait(() => All<Image>().Any() && All<MediaElement>().Any(), 100);
            Click("▶  播放"); await Wait(() => player?.Position.TotalSeconds > 0, 100); Click("Ⅱ  暂停");
            Choose([audio], -1); await Wait(() => All<MediaElement>().Any(), 100); Click("▶  播放"); await Wait(() => player?.Position.TotalSeconds > 0, 100);
            Choose([doc], -1); await Wait(() => All<TextBlock>().Any(t => t.Text.Contains("中文转换测试")), 100);
        });
        await Test("裁剪新框、移动、四边、四角、预览和批量导出", async () =>
        {
            var output = await RunUI(10, [pic, pic2], 2, () =>
            {
                var surface = All<CropSurface>().Single();
                void Drag(int x, int y, int u, int v)
                {
                    surface.Begin(surface.ScreenAt(x, y)); surface.Drag(surface.ScreenAt(u, v));
                }
                void Check(int x, int y, int w, int h) => Assert(surface.Region == new Int32Rect(x, y, w, h), surface.Region.ToString());
                Drag(260, 150, 60, 30); Check(60, 30, 200, 120);
                Drag(160, 90, 180, 100); Check(80, 40, 200, 120);
                Drag(80, 100, 60, 100); Drag(280, 100, 260, 100); Drag(160, 40, 160, 30); Drag(160, 160, 160, 150);
                Check(60, 30, 200, 120);
                Drag(60, 30, 65, 35); Drag(260, 35, 255, 40); Drag(255, 150, 250, 145); Drag(65, 145, 70, 140);
                Check(70, 40, 180, 100);
                Drag(100, 90, -100, -100); Check(0, 0, 180, 100);
                Click("恢复全图"); Check(0, 0, 320, 180);
                Drag(20, 20, 160, 120); Click("重新框选"); Drag(40, 30, 280, 150); Check(40, 30, 240, 120);
                var live = (CroppedBitmap)All<Image>().Single().Source;
                Assert(live.SourceRect == surface.Region, "预览区域不符"); Snapshot("crop");
            });
            foreach (var path in output)
            {
                using var bitmap = SkiaSharp.SKBitmap.Decode(path);
                Assert(path.Contains("乙") ? bitmap.Width == 135 && bitmap.Height == 213 : bitmap.Width == 240 && bitmap.Height == 120, "实际尺寸 " + bitmap.Width + "x" + bitmap.Height);
            }
        });
        await Test("GIF 默认 5 秒", async () => await Duration((await RunUI(11, [video]))[0], 5));
        await Test("音量调整 50%", async () => await Duration((await RunUI(12, [video], 1, () => All<Slider>()[0].Value = 50))[0], 7));
        await Test("图片合成 PDF，逐页转 PNG / JPG", async () =>
        {
            var pdf = (await RunUI(14, [pic, pic2], 1, () => Click("下移")))[0];
            Home(0); Choose([pdf], -1); await Wait(() => All<Image>().Any(), 100);
            foreach (var ext in new[] { "png", "jpg" })
            {
                var first = (await RunUI(13, [pdf], 1, () => All<ComboBox>().Single(c => c.Items.Contains("JPG")).SelectedItem = ext.ToUpperInvariant()))[0];
                Assert(Directory.GetFiles(Path.GetDirectoryName(first)!, "*." + ext).Length == 2, first);
                using var page1 = SkiaSharp.SKBitmap.Decode(first); using var page2 = SkiaSharp.SKBitmap.Decode(Path.Combine(Path.GetDirectoryName(first)!, "page-0002." + ext));
                Assert(page1.Height > page1.Width && page2.Height < page2.Width, "PDF 顺序错误");
            }
        });
        await Test("行内编辑、悬停、示例、删除撤销", async () => { Tool(15, null); await Task.Delay(100); await CheckInline(store); });
        jsonDraft = "";
        await Test("JSON 格式化、压缩、树、转义、Unicode、错误校验", async () =>
        {
            Tool(15, null); Click("示例"); await Task.Delay(400);
            Assert(All<TreeView>().First().Items.Count == 1, "tree");
            Click("压缩"); var json = jsonDraft; Assert(!json.Contains('\n'), json);
            Click("添加转义"); Assert(jsonDraft != json, "escape"); Click("去除转义"); Assert(jsonDraft == json, "unescape");
            Click("中文转 Unicode"); Click("Unicode 转中文"); Assert(jsonDraft == json, "unicode"); Click("格式化"); Assert(jsonDraft.Contains('\n'), "format");
            All<TextEditor>()[0].Text = "{"; await Task.Delay(400); Assert(All<TextBlock>().Any(t => t.Text.Contains("字节")), "校验");
        });
        await Test("文本对比 · 中文、表情、换行和长文", () =>
        {
            var deletion = Compare("买衣服不知道买男款还是女款", "买男款还是女款").Single();
            Assert(deletion.Old == new SpanChange(0, 6, 6) && deletion.New.Count == 0, "句首删除");
            var emoji = Compare("甲👩‍💻乙", "甲👍🏽乙").Single();
            Assert(emoji.Old.Count == 1 && emoji.New.Count == 1, "表情");
            Assert(Compare("A b\r\n中文", "ab中文", true, true).Count == 0, "忽略选项");
            Assert(Compare("a\r\nb", "a\nb").Count == 0, "换行符");
            Assert(Compare("", "hello").Single().New.Count == 5, "空文本");
            var many = string.Join("\n", Enumerable.Range(0, 2000).Select(i => $"段落 {i}。"));
            Assert(Compare(many, many.Replace("段落 1。", "段落 A。").Replace("段落 1998。", "段落 B。")).Count == 2, "长文");
            return Task.CompletedTask;
        });
        await Test("文本对比 · 实时高亮、交换、跳转和清空", async () =>
        {
            Tool(21, null); var editors = All<TextEditor>();
            editors[0].Text = "买衣服不知道买男款还是女款";
            editors[1].Text = "买男款还是女款";
            bool Has(string s) => All<TextBlock>().Any(t => t.Text == s);
            await Wait(() => Has("− 删除 6 字"), 60); await Task.Delay(120); Snapshot("comparison");
            Click("下一处"); Assert(editors[0].SelectedText == "买衣服不知道", "跳转");
            Click("交换左右"); await Wait(() => Has("+ 新增 6 字"), 60);
            editors[0].Text = "会议定在周三下午两点。\n参会人：小林、小张\n请带好电脑。";
            editors[1].Text = "会议定在周五下午三点。\n参会人：小林、小张、小王\n请带好电脑。";
            await Wait(() => Has("3 处差异"), 60); await Task.Delay(100); Snapshot("comparison-more");
            Click("清空"); Assert(editors.All(e => e.Text == ""), "清空");
            string l = Path.Combine(store, "left.txt"), r = Path.Combine(store, "right.txt");
            File.WriteAllText(l, "Ab c"); File.WriteAllText(r, "abc");
            ((Action<string[], double>)page.Tag)([l, r], 0);
            foreach (var option in All<CheckBox>().Take(2)) { option.IsChecked = true; option.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            await Wait(() => Has("按当前选项无差异"), 60);
        });
        foreach (int id in new[] { 16, 17, 18, 19, 20, 22 }) await Test(labels[id], async () =>
        {
            Tool(id, id is 19 or 22 ? [pic, pic2] : null); UpdateLayout(); var boxes = All<TextBox>();
            async Task<string> Result(string name)
            {
                Click(name); await Wait(() => boxes[^1].Text != "处理中…"); return boxes[^1].Text;
            }
            switch (id)
            {
                case 16: boxes[0].Text = "中文"; boxes[0].Text = await Result("编码"); Assert(await Result("解码") == "中文", "base64"); break;
                case 17: boxes[0].Text = "0"; Assert((await Result("转日期时间")).Contains("1970"), "epoch"); boxes[0].Text = "1970-01-01T00:00:00Z"; Assert((await Result("转时间戳")).EndsWith("0"), "time"); break;
                case 18: boxes[0].Text = "a+"; boxes[1].Text = "AA"; Assert((await Result("忽略大小写")).Contains("AA"), "regex"); break;
                case 19: foreach (var algo in new[] { "SHA-256", "SHA-512", "MD5" }) Assert((await Result(algo)).Contains(await HashFile(pic, algo)), algo); break;
                case 20:
                    boxes[0].Text = "OmniBox 中文"; Click("生成二维码"); var bmp = (BitmapSource)All<Image>().Single().Source;
                    var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); using (var stream = File.Create(Path.Combine(store, "qr.png"))) enc.Save(stream); break;

                case 22: boxes[0].Text = "预览"; Assert(All<ListBox>().First().Items[0]!.ToString()!.Contains("预览"), "rename"); break;
            }
        });
        await Test("任务记录和输出目录", () =>
        {
            Home(5); Assert(history.Count > 20 && history.All(e => File.Exists(e.Result)) && File.Exists(Path.Combine(store, "tasks.json")), "history"); return Task.CompletedTask;
        });
        await Test("文件工具拖入 JSON", () => { Home(8); Choose([Path.Combine(store, "tasks.json")], -1); Assert(screen == 32, "未进入重命名"); return Task.CompletedTask; });
        await Test("源目录、重名保护、损坏文件与队列恢复", async () =>
        {
            var broken = Path.Combine(store, "损坏.png"); File.WriteAllText(broken, "invalid");
            var original = await HashFile(pic, "SHA-256");
            dir = ""; Home(0); Choose([broken, pic], 3); Click("开始处理"); await Wait(() => current == null && queue.Count == 0);
            Assert(history[1].State == "失败" && history[0].State == "已完成" && Path.GetDirectoryName(history[0].Result) == store && history[0].Result.EndsWith("_3.png") && await HashFile(pic, "SHA-256") == original, "queue");
            Assert(!Directory.EnumerateFiles(store, "omni-*").Any(), "temp"); dir = store;
        });
        await Test("批量重命名、冲突和失败回滚", () =>
        {
            string[] input = [Path.Combine(store, "a.txt"), Path.Combine(store, "b.txt")]; foreach (var f in input) File.WriteAllText(f, f);
            try { RenamePlan(input, "", "", "a", "b", 1, 3, false); throw new Exception("collision"); } catch (IOException) { }
            var target = RenamePlan(input, "新_", "", "", "", 1, 3, true);
            File.WriteAllText(target[1], "occupied");
            try { ApplyRename(input, target); throw new Exception("overwrite"); } catch (IOException) { }
            Assert(input.All(File.Exists) && !File.Exists(target[0]) && File.ReadAllText(target[1]) == "occupied", "rollback");
            var ok = RenamePlan(input, "完成_", "", "", "", 1, 3, true); ApplyRename(input, ok);
            Assert(ok.All(File.Exists) && File.ReadAllText(ok[1]) == input[1], "rename");
            return Task.CompletedTask;
        });
        void SideButton(bool forward)
        {
            var button = forward ? System.Windows.Input.MouseButton.XButton2 : System.Windows.Input.MouseButton.XButton1;
            var ev = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = PreviewMouseDownEvent };
            page.RaiseEvent(ev); Assert(ev.Handled, "侧键未处理");
        }
        await Test("鼠标侧键后退、前进、分支与任务刷新", async () =>
        {
            Home(0); past.Clear(); future.Clear(); SideButton(false); Assert(screen == 0, "首页边界");
            Home(1); Home(5); Update(); Update(); SideButton(false); Assert(screen == 1, "任务刷新重复");
            SideButton(true); Assert(screen == 5, "前进"); SideButton(false); Home(7); SideButton(true);
            Assert(screen == 7 && future.Count == 0, "分支历史"); SideButton(false); SideButton(false); Assert(screen == 0, "返回首页");
            await Task.Delay(80); Snapshot("navigation");
        });
        await Test("侧键保留预览文件、裁剪区域和 JSON 草稿", async () =>
        {
            Choose([pic, pic2], -1); Click("下一项"); await Wait(() => All<Image>().Any(), 100);
            Tool(10, [pic]); await Wait(() => Btn("开始处理") != null, 100); UpdateLayout();
            var surface = All<CropSurface>().Single(); surface.Begin(surface.ScreenAt(30, 20)); surface.Drag(surface.ScreenAt(130, 90));
            SideButton(false); await Wait(() => All<Image>().Any(i => i.Source.Height > i.Source.Width), 100);
            Assert(screen == FilePreviewScreen, "预览"); SideButton(true); UpdateLayout();
            Assert(All<CropSurface>().Single().Region == new Int32Rect(30, 20, 100, 70), "选区丢失");
            Tool(15, null); All<TextEditor>().Single().Text = "[123]"; SideButton(false); SideButton(true);
            Assert(All<TextEditor>().Single().Text == "[123]", "草稿丢失");
        });
        await Test("剪辑页侧键恢复与暂停", async () =>
        {
            Home(0); Tool(0, [video]); await Wait(() => Btn("导出文件") != null, 100);
            All<TextBox>()[0].Text = "1"; All<TextBox>()[1].Text = "4";
            Click("播放"); await Wait(() => player?.Position.TotalSeconds > 4, 100);
            SideButton(false); Assert(screen == 0 && player == null, "离开时未关闭播放器");
            await Task.Delay(100); SideButton(true); await Task.Delay(300);
            Assert(screen == 10 && All<TextBox>()[0].Text == "1" && All<TextBox>()[1].Text == "4" && Btn("播放") != null, "剪辑恢复");
            Click("播放"); await Wait(() => player?.Position.TotalSeconds > 4, 100); Home(0);
        });

        Record("DONE"); Environment.ExitCode = File.ReadAllText(log).Contains("FAIL") ? 1 : 0; Close();
    }
}









