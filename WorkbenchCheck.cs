using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;

partial class Box
{
    // Run with --workbench-check <output>. Main isolates both history and favorites.
    async Task CheckWorkbench(string output)
    {
        static void Check(bool pass, string reason)
        {
            if (!pass) throw new InvalidOperationException(reason);
        }
        static void Tap(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void CheckHeader()
        {
            UpdateLayout();
            foreach (var button in FindControls<Button>(header).Where(b => b.IsVisible))
            {
                var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), this);
                var hit = InputHitTest(center);
                Check(hit is DependencyObject visual && (visual == button || button.IsAncestorOf(visual)) &&
                      WindowChrome.GetIsHitTestVisibleInChrome((IInputElement)hit), $"标题栏点击区域异常 {button.Name}");
            }
        }
        void CheckWindowCorners()
        {
            var frame = (FrameworkElement)Content;
            var w = frame.ActualWidth;
            var h = frame.ActualHeight;
            Check(AllowsTransparency && Background is SolidColorBrush { Color.A: 0 }, "主窗口背景不透明");
            Check(frame.Clip is RectangleGeometry mask && mask.RadiusX >= 16 && mask.RadiusY >= 16 &&
                  mask.FillContains(new Point(w / 2, h / 2)) &&
                  !mask.FillContains(new Point(1, 1)) && !mask.FillContains(new Point(w - 1, 1)) &&
                  !mask.FillContains(new Point(1, h - 1)) && !mask.FillContains(new Point(w - 1, h - 1)),
                  "主窗口四角缺少裁剪");
        }
        static Button Named(DependencyObject root, string caption) =>
            FindControls<Button>(root).First(b => AutomationProperties.GetName(b) == caption || b.Content?.ToString() == caption);
        void ChooseAppearance(string name)
        {
            var card = Named(page, name);
            UpdateLayout();
            var center = card.TranslatePoint(new Point(card.ActualWidth / 2, card.ActualHeight / 2), this);
            Check(InputHitTest(center) is DependencyObject hit && (hit == card || card.IsAncestorOf(hit)),
                $"{name}预览无法点击");
            Tap(card);
        }
        void Shot(string file, FrameworkElement? view = null)
        {
            view ??= (FrameworkElement)Content;
            view.UpdateLayout();
            var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(Path.Combine(output, file + ".png"));
            png.Save(stream);
        }
        void InPicker(Action open, Action<Window> test)
        {
            var operation = Dispatcher.InvokeAsync(() =>
            {
                var dialog = OwnedWindows.Cast<Window>().Single();
                try { test(dialog); }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }, DispatcherPriority.ApplicationIdle);
            open();
            operation.Task.GetAwaiter().GetResult();
        }
        try
        {
            await Task.Delay(250);
            CheckHeader();
            CheckWindowCorners();
            Shot("empty");
            history = [new("12-15 20:15   图片压缩   ·   产品封面.png", "已完成", Path.Combine(store, "产品封面.jpg")),
                       new("12-15 20:10   Word 转 PDF   ·   会议纪要.docx", "已完成", Path.Combine(store, "会议纪要.pdf"))];
            current = new Job(2, "海边日落.mp4", store, "mp3");
            taskProgress = new("提取音频", .68);
            Update();
            await Task.Delay(220);
            Shot("desk");
            Check(FindControls<ProgressBar>(page).Single().Value == 68, "首页进度");
            current = null;
            Update();
            Tap(header.Catalog);
            await Task.Delay(190);
            Shot("all");
            Check(FindControls<UniformGrid>(page).Single().Children.Count == labels.Length, "工具数量");
            Tap(Named(page, "图片处理"));
            Tap(Named(page, "图片压缩"));
            Check(screen == 14, "工具跳转");
            Width = 850;
            await Task.Delay(170);
            Shot("detail");
            Tap(header.Back);
            CheckHeader();
            Check(screen == 1, "后退");
            Tap(header.Forward);
            Check(screen == 14, "前进");
            Tap(header.Desk);
            await Task.Delay(180);
            Shot("narrow");
            InPicker(CustomizeTools, dialog =>
            {
                Shot("custom", (FrameworkElement)dialog.Content);
                Tap(Named(dialog, "下移视频剪辑"));
                Tap(Named(dialog, "保存"));
            });
            Check(Favorites().Take(2).SequenceEqual(new[] { 2, 0 }), "保存快捷顺序");
            InPicker(SearchTools, dialog =>
            {
                var query = FindControls<TextBox>(dialog).Single();
                query.Text = "json";
                Shot("search", (FrameworkElement)dialog.Content);
                Tap(Named(dialog, "JSON 格式化"));
            });
            Check(screen == 25, "搜索跳转");
            await Task.Delay(180);
            Shot("json");
            Tap(header.Tasks);
            await Task.Delay(150);
            Shot("tasks");
            Tap(header.Desk);
            var sample = Path.Combine(store, "image.png");
            File.Copy(Path.Combine(output, "empty.png"), sample);
            HandleDrop(new DataObject(DataFormats.FileDrop, new[] { sample }), 0);
            Check(screen == FilePreviewScreen, "拖放图片");
            await Task.Delay(350);
            Shot("drop");
            Tap(FindControls<Button>(page).Single(b => Equals(b.Tag, 4)));
            Check(screen == 14 && FindControls<ComboBox>(page).Any(), "拖放后选择图片压缩");
            await Task.Delay(350);
            Check(FindControls<Image>(page).Any(i => i.Height == 172 && i.Source != null), "图片工具源文件预览");
            Shot("compression");
            Tool(22, [sample, Path.Combine(output, "empty.png")]);
            UpdateLayout();
            var removeName = FindControls<CheckBox>(page).Single(c => Equals(c.Content, "删除原文件名（保留扩展名）"));
            var names = FindControls<ListBox>(page).Single();
            Check(names.Items.Count == 2 && names.Items[0].ToString()!.EndsWith("→     001.png") &&
                  names.Items[1].ToString()!.EndsWith("→     002.png"), "默认按序号重命名");
            removeName.IsChecked = false;
            Check(names.Items[0].ToString()!.EndsWith("image001.png"), "保留原文件名");
            removeName.IsChecked = true;
            Check(names.Items[0].ToString()!.EndsWith("→     001.png"), "删除原文件名");
            removeName.IsChecked = false;
            var rule = new RenameRule("test_", "", "", "", "8", "2", false, true, true);
            RememberTool(22, new(DateTimeOffset.Now, "重命名规则", "test_08", System.Text.Json.JsonSerializer.Serialize(rule)));
            InPicker(() => Tap(Named(page, "历史记录")), dialog => Tap(Named(dialog, "回填")));
            Check(removeName.IsChecked == true && names.Items[0].ToString()!.EndsWith("test_08.png") && File.Exists(sample), "仅回填重命名规则");
            var randomStep = FindControls<CheckBox>(page).Single(c => Equals(c.Content, "随机跳数"));
            var secondName = names.Items[1].ToString()!;
            Check(randomStep.IsChecked == true && int.Parse(secondName.Split("test_")[1][..2]) is >= 9 and <= 17, "随机跳数范围");
            removeName.IsChecked = false;
            removeName.IsChecked = true;
            Check(names.Items[1].ToString() == secondName, "刷新预览应保留随机编号");
            HandleDrop(new DataObject(DataFormats.FileDrop, new[] { sample }), 0);
            Check(FindControls<ListBox>(page).Single() == names && names.Items.Count == 1 &&
                  names.Items[0].ToString() == "image.png     →     test_08.png" &&
                  FindControls<TextBlock>(page).Any(t => t.Text == "重命名预览 · 1 个文件"), "拖入新文件保留表单并更新数量");
            Choose([sample, Path.Combine(output, "empty.png")], 22);
            Check(names.Items.Count == 2 && names.Items[1].ToString() == secondName && randomStep.IsChecked == true,
                "重新选择文件保留随机编号");
            Tool(12, null);
            await Task.Delay(130);
            Shot("volume");
            Tool(15, null);
            var editor = FindControls<TextEditor>(page).Single();
            editor.Document.Insert(0, JsonDemo);
            editor.Select(2, 3);
            await Task.Delay(330);
            Tap(header.Settings);
            await Task.Delay(180);
            Shot("settings-narrow");
            Width = 1120;
            await Task.Delay(180);
            Shot("settings-light");
            ChooseAppearance("深色");
            await Task.Delay(250);
            Check(DarkMode && ReadDarkMode(), "深色偏好未保存");
            Check(((SolidColorBrush)header.Background).Color == C(Palette.Paper).Color &&
                C(Palette.Paper).Color.R < 60, "标题栏和内容区未同步切换深色");
            Shot("settings-dark");
            CheckWindowCorners();
            Tap(header.Back);
            await Task.Delay(250);
            Check(editor == FindControls<TextEditor>(page).Single() && editor.Text == JsonDemo &&
                  editor.CanUndo && editor.SelectionLength == 3, "切换主题丢失编辑状态");
            Shot("dark-json");
            Tap(header.Desk);
            await Task.Delay(240);
            Shot("dark-desk");
            Tap(header.Catalog);
            await Task.Delay(240);
            Shot("dark-catalog");
            OpenTool(7);
            await Task.Delay(180);
            Check(screen == 6 && FindControls<ComboBox>(page).Any(), "语音设置入口");
            Shot("dark-speech");
            Tap(Named(page, "本地组件"));
            await Task.Delay(100);
            Shot("dark-components");
            Tap(Named(page, "关于 OmniBox"));
            await Task.Delay(100);
            Shot("dark-about");
            Tap(header.Desk);
            Tap(header.Back);
            Check(FindControls<Button>(page).Any(b => b.Content?.ToString() == "打开数据目录"), "设置分区未恢复");
            Tool(21, null);
            var compare = FindControls<TextEditor>(page).ToArray();
            compare[0].Text = "old";
            compare[1].Text = "new";
            await Task.Delay(360);
            Shot("dark-compare");
            Tap(header.Settings);
            await Task.Delay(180);
            ChooseAppearance("浅色");
            await Task.Delay(200);
            Check(!DarkMode && !ReadDarkMode() && C(Palette.Paper).Color == Colors.White, "恢复浅色失败");
            CheckHeader();
            Tap(header.Back);
            await Task.Delay(150);
            Shot("restored-compare");
            Check(ReadLog(21).Items.Any(x => x.Input == "old" && x.Extra == "new"), "对比历史");
            Tool(17, null);
            UpdateLayout();
            Tap(Named(page, "今天零点"));
            var stamp = FindControls<TextBox>(page).First(t => !t.IsReadOnly);
            string midnight = new DateTimeOffset(DateTime.Today).ToUnixTimeSeconds().ToString();
            Check(stamp.Text == midnight, "今日时间戳");
            FindControls<ComboBox>(page).Single().SelectedIndex = 1;
            Check(stamp.Text == midnight + "000", "切换毫秒");
            Shot("timestamp");
            InPicker(() => Tap(Named(page, "历史记录")), dialog =>
            {
                Shot("tool-history", (FrameworkElement)dialog.Content);
                Tap(Named(dialog, "回填"));
            });
            Check(stamp.Text == midnight, "回填时间戳");
            InPicker(() => Tap(Named(page, "历史记录")), dialog => Tap(Named(dialog, "删除")));
            Check(ReadLog(17).Items.Count == 0, "删除历史");
            foreach (var id in new[] { 16, 18 })
            {
                Tool(id, null);
                UpdateLayout();
                var inputs = FindControls<TextBox>(page).Where(t => !t.IsReadOnly).ToArray();
                if (id == 18) inputs[0].Text = "[a-z]+";
                inputs[^1].Text = "abc";
                Tap(Named(page, id == 16 ? "编码" : "测试匹配"));
                await Task.Delay(250);
                var saved = ReadLog(id).Items.Single();
                Check(saved.Input == "abc" && (id == 16 ? saved.Result == "YWJj" : saved.Extra == "[a-z]+"), "转换历史");
            }
            Tool(15, null);
            UpdateLayout();
            jsonDraft = "{\"check\":1}";
            Tap(Named(page, "格式化"));
            Check(ReadLog(15).Items.First().Input == "{\"check\":1}", "JSON 历史");
            Tool(20, null);
            UpdateLayout();
            var qrText = FindControls<TextBox>(page).Single();
            qrText.Text = "OmniBox 二维码";
            Tap(Named(page, "生成二维码"));
            qrText.Clear();
            InPicker(() => Tap(Named(page, "历史记录")), dialog => Tap(Named(dialog, "回填")));
            Check(qrText.Text == "OmniBox 二维码" && FindControls<Image>(page).Any(i => i.Height == 250 && i.Source != null), "二维码回填");
            Tool(19, [sample]);
            UpdateLayout();
            Tap(Named(page, "SHA-256"));
            await Task.Delay(250);
            var digest = await HashFile(sample, "SHA-256");
            Check(ReadLog(19).Items.Single().Result.Contains(digest), "哈希记录");
            Tool(19, null);
            UpdateLayout();
            InPicker(() => Tap(Named(page, "历史记录")), dialog =>
                InPicker(() => Tap(Named(dialog, "查看")), details =>
                {
                    FindControls<TextBox>(details).Single(t => !t.IsReadOnly).Text = digest.ToLowerInvariant();
                    Check(FindControls<TextBlock>(details).Any(t => t.Text == "匹配 · image.png"), "哈希匹配");
                }));
            Tool(CurrencyTool, null);
            UpdateLayout();
            var manualRate = FindControls<CheckBox>(page).Single();
            manualRate.IsChecked = true;
            manualRate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var money = FindControls<TextBox>(page).Single(t => AutomationProperties.GetHelpText(t) == "输入金额");
            var rate = FindControls<TextBox>(page).Single(t => AutomationProperties.GetHelpText(t) == "输入汇率");
            rate.Text = "7.25";
            money.Text = "12";
            await Task.Delay(800);
            Check(ReadLog(CurrencyTool).Items.Single().Result == "87.00", "货币换算历史");
            money.Clear();
            InPicker(() => Tap(Named(page, "历史记录")), dialog => Tap(Named(dialog, "回填")));
            Check(money.Text == "12" && rate.Text == "7.25" && manualRate.IsChecked == true, "回填历史汇率");
            Width = 850;
            Height = 580;
            await Task.Delay(160);
            File.WriteAllText(Path.Combine(store, "prompts.json"), """[{"Title":"示例标题","Body":"示例正文"}]""");
            foreach (var id in new[] { 0, 1, 2, 3, 4, 5, 6, 9, 10, 11, 12, 13, 14, 16, 17, 18, 19, 20, 22, 23 })
            {
                Tool(id, id is 2 or 3 or 4 or 5 or 9 or 12 or 13 or 14 or 19 or 22 ? [sample] : null);
                UpdateLayout();
                var columns = page.Children.OfType<Grid>().First(g => g.ColumnDefinitions.Count == 3);
                var leftPane = (FrameworkElement)columns.Children[0];
                var rightPane = (FrameworkElement)columns.Children[1];
                Check(leftPane.ActualWidth > 260 && rightPane.ActualWidth > 260 &&
                    rightPane.TranslatePoint(new Point(), columns).X > leftPane.ActualWidth, labels[id] + " 双栏宽度");
                foreach (var pane in new[] { leftPane, rightPane })
                    foreach (var button in FindControls<Button>(pane).Where(b => b.IsVisible))
                        Check(button.TranslatePoint(new Point(button.ActualWidth, 0), pane).X <= pane.ActualWidth + 1,
                            $"{labels[id]} 按钮越界 {button.Content}");
                if (id == 23) Check(FindControls<TextBox>(rightPane).Single().Text == "示例正文", "提示词正文");
                if (id is 12 or 18 or 22 or 23) Shot("columns-" + id);
            }
            foreach (int id in new[] { 15, 16, 17, 18, 19, 20, 21, 22, CurrencyTool })
            foreach (bool selected in id is 19 or 22 ? new[] { false, true } : new[] { false })
            {
                Tool(id, selected ? [sample] : null);
                UpdateLayout();
                var historyButton = FindControls<Button>(page).Single(b => AutomationProperties.GetName(b) == "历史记录");
                var corner = historyButton.TranslatePoint(new Point(historyButton.ActualWidth, 0), page);
                Check(Math.Abs(page.ActualWidth - corner.X) <= 1 && Math.Abs(corner.Y) <= 1 &&
                    historyButton.ActualHeight == 40, labels[id] + " 历史记录应在标题栏最右侧");
                InPicker(() => Tap(historyButton), dialog => Check(dialog.Title == labels[id] + " · 历史记录", "历史记录窗口"));
            }
            File.WriteAllText(Path.Combine(output, "check.txt"), "PASS");
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(output, "check.txt"), e.ToString());
            Environment.ExitCode = 1;
        }
        finally { current = null; Close(); }
    }
}
