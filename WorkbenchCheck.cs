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
            await Task.Delay(150);
            Shot("compression");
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
