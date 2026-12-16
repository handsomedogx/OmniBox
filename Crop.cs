using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;

partial class Box
{
    sealed class CropSurface : FrameworkElement
    {
        readonly BitmapSource source;
        int W => source.PixelWidth;
        int H => source.PixelHeight;
        public Int32Rect Region { get; private set; }
        public bool DrawMode = true;
        public Action? Changed;
        [Flags] enum Hit { New = 0, Left = 1, Right = 2, Top = 4, Bottom = 8, Move = 16 }
        Hit action;
        Point origin;
        Int32Rect before;
        double Scale => Math.Max(.00001, Math.Min((ActualWidth - 30) / W, (ActualHeight - 30) / H));
        public Point ScreenAt(double x, double y) => new((ActualWidth - W * Scale) / 2 + x * Scale, (ActualHeight - H * Scale) / 2 + y * Scale);
        Point Pixel(Point p)
        {
            var d = p - ScreenAt(0, 0);
            return new(Math.Clamp(Math.Round(d.X / Scale), 0, W), Math.Clamp(Math.Round(d.Y / Scale), 0, H));
        }
        Rect Outline => new(ScreenAt(Region.X, Region.Y), ScreenAt(Region.X + Region.Width, Region.Y + Region.Height));
        public CropSurface(BitmapSource image)
        {
            source = image; Focusable = true; ClipToBounds = true;
            ResetRegion();
            MouseLeftButtonDown += (_, e) => { var p = e.GetPosition(this); var bounds = new Rect(ScreenAt(0, 0), ScreenAt(W, H)); bounds.Inflate(8, 8); if (!bounds.Contains(p)) return; Focus(); Begin(p); CaptureMouse(); e.Handled = true; };
            MouseMove += (_, e) =>
            {
                var p = e.GetPosition(this); if (IsMouseCaptured) Drag(p);
                else Cursor = HitAt(p) switch
                {
                    Hit.Move => Cursors.SizeAll,
                    Hit.Left or Hit.Right => Cursors.SizeWE,
                    Hit.Top or Hit.Bottom => Cursors.SizeNS,
                    Hit.New => Cursors.Cross,
                    (Hit.Left | Hit.Top) or (Hit.Right | Hit.Bottom) => Cursors.SizeNWSE,
                    _ => Cursors.SizeNESW
                };
            };
            MouseLeftButtonUp += (_, e) => { if (IsMouseCaptured) { Drag(e.GetPosition(this)); ReleaseMouseCapture(); } };
            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && IsMouseCaptured) { Region = before; ReleaseMouseCapture(); Notify(); e.Handled = true; return; }
                int step = Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1;
                var (dx, dy) = e.Key switch { Key.Left => (-step, 0), Key.Right => (step, 0), Key.Up => (0, -step), Key.Down => (0, step), _ => (0, 0) };
                if (dx == 0 && dy == 0) return;
                before = Region; Move(dx, dy); Notify(); e.Handled = true;
            };
        }
        public void ResetRegion() { Region = new(0, 0, W, H); DrawMode = true; Notify(); }
        void Notify() { InvalidateVisual(); Changed?.Invoke(); }
        Hit HitAt(Point p)
        {
            var r = Outline; var box = r; box.Inflate(8, 8);
            if (!box.Contains(p)) return Hit.New;
            if (!DrawMode && r.Contains(p) && Math.Abs(p.X - r.X - r.Width / 2) < Math.Min(4, r.Width / 3) && Math.Abs(p.Y - r.Y - r.Height / 2) < Math.Min(4, r.Height / 3)) return Hit.Move;
            Hit h = Hit.New;
            if (Math.Min(Math.Abs(p.X - r.Left), Math.Abs(p.X - r.Right)) <= 7) h |= p.X < r.Left + r.Width / 2 ? Hit.Left : Hit.Right;
            if (Math.Min(Math.Abs(p.Y - r.Top), Math.Abs(p.Y - r.Bottom)) <= 7) h |= p.Y < r.Top + r.Height / 2 ? Hit.Top : Hit.Bottom;
            return h == Hit.New && !DrawMode && r.Contains(p) ? Hit.Move : h;
        }
        public void Begin(Point p) { before = Region; origin = Pixel(p); action = HitAt(p); }
        void Move(int dx, int dy) => Region = new(Math.Clamp(before.X + dx, 0, W - before.Width), Math.Clamp(before.Y + dy, 0, H - before.Height), before.Width, before.Height);
        public void Drag(Point p)
        {
            var q = Pixel(p); int dx = (int)(q.X - origin.X), dy = (int)(q.Y - origin.Y);
            int x = before.X, y = before.Y, right = x + before.Width, bottom = y + before.Height;
            if (action == Hit.Move) Move(dx, dy);
            else if (action == Hit.New)
            {
                if (dx == 0 || dy == 0) return;
                Region = new((int)Math.Min(origin.X, q.X), (int)Math.Min(origin.Y, q.Y), Math.Abs(dx), Math.Abs(dy));
            }
            else
            {
                if (action.HasFlag(Hit.Left)) x = Math.Clamp(x + dx, 0, right - 1);
                if (action.HasFlag(Hit.Right)) right = Math.Clamp(right + dx, x + 1, W);
                if (action.HasFlag(Hit.Top)) y = Math.Clamp(y + dy, 0, bottom - 1);
                if (action.HasFlag(Hit.Bottom)) bottom = Math.Clamp(bottom + dy, y + 1, H);
                Region = new(x, y, right - x, bottom - y);
            }
            if (dx != 0 || dy != 0) DrawMode = false;
            Notify();
        }
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            var full = new Rect(ScreenAt(0, 0), ScreenAt(W, H)); var r = Outline;
            dc.DrawImage(source, full);
            dc.DrawGeometry(C("#A0060911"), null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(r)));
            var line = new Pen(C("#85FFFFFF"), 1);
            for (int i = 1; i < 3; i++)
            {
                double x = r.X + r.Width * i / 3, y = r.Y + r.Height * i / 3;
                dc.DrawLine(line, new(x, r.Top), new(x, r.Bottom)); dc.DrawLine(line, new(r.Left, y), new(r.Right, y));
            }
            var edge = new Pen(C("#7999FF"), 2);
            dc.DrawRectangle(null, edge, r);
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++)
            {
                if (i == 1 && j == 1) continue;
                dc.DrawRoundedRectangle(Brushes.White, edge, new Rect(r.X + r.Width * i / 2 - 4, r.Y + r.Height * j / 2 - 4, 8, 8), 2, 2);
            }
        }
        public string Filter()
        {
            var r = Region;
            return $"crop=w='max(1,round(iw*{r.Width}/{W}))':h='max(1,round(ih*{r.Height}/{H}))':x=round(iw*{r.X}/{W}):y=round(ih*{r.Y}/{H}):exact=1";
        }
    }
    async Task<Func<string>> Crop(string file)
    {
        var token = timer;
        var pic = await LoadFrame(file, true);
        if (token != timer) return () => "";
        var surface = new CropSurface(pic);
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new() { Width = new(1.8, GridUnitType.Star) }); layout.ColumnDefinitions.Add(new());
        var image = new Image { Stretch = Stretch.Uniform };
        var dims = T("", 14, Palette.Accent, true); dims.HorizontalAlignment = HorizontalAlignment.Center;
        var panel = new DockPanel();
        var heading = T("裁剪预览", 14, bold: true); DockPanel.SetDock(heading, Dock.Top); panel.Children.Add(heading);
        DockPanel.SetDock(dims, Dock.Bottom); panel.Children.Add(dims); image.Margin = new(0, 12, 0, 10); panel.Children.Add(image);
        var preview = new Border { Background = C(Palette.Panel), Child = panel, Padding = new(14), CornerRadius = new(10), Margin = new(10, 0, 0, 0) };
        Grid.SetColumn(preview, 1); layout.Children.Add(new Border { Child = surface, CornerRadius = new(10), Background = C("#090B11") }); layout.Children.Add(preview);
        var info = T("", 12, Palette.Muted); Button draw = null!, move = null!; draw = B("重新框选", () => { surface.DrawMode = true; UpdateMode(); });
        move = B("移动选区", () => { surface.DrawMode = false; UpdateMode(); });
        var reset = B("恢复全图", surface.ResetRegion);

        void UpdateMode()
        {
            draw.Background = C(surface.DrawMode ? Palette.Tint : Palette.Paper);
            move.Background = C(!surface.DrawMode ? Palette.Tint : Palette.Paper);
            draw.BorderBrush = C(surface.DrawMode ? Palette.Focus : Palette.Outline);
            move.BorderBrush = C(!surface.DrawMode ? Palette.Focus : Palette.Outline);
            info.Text = surface.DrawMode ? "拖动绘制新选区，边框和角点可调整大小" : "拖动内部移动，拖边或角缩放，方向键微调";
        }
        surface.Changed = () =>
        {
            var r = surface.Region;
            image.Source = new CroppedBitmap(pic, r);
            dims.Text = $"{r.Width} × {r.Height} px"; UpdateMode();
        };
        surface.ResetRegion();
        Add(Row(draw, move, reset, info), 10); Add(layout, 10);
        void Resize() => layout.Height = Math.Clamp(ActualHeight - 443, 260, 780);
        TrackSize(layout, Resize);
        return surface.Filter;
    }
}



