using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

partial class Box
{
    void InstallWindowFrame(DockPanel root)
    {
        // Clip the entire surface, including the title and status bars. The window
        // behind it must be transparent or Windows can fill in the corners.
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        const double radius = 20;
        var outline = new Border
        {
            CornerRadius = new(radius), BorderThickness = new(1), BorderBrush = C(Palette.Outline),
            IsHitTestVisible = false
        };
        var mask = new RectangleGeometry();
        var frame = new Grid { Clip = mask, Children = { root, outline } };
        Content = frame;
        void UpdateCorners()
        {
            var max = WindowState == WindowState.Maximized;
            mask.Rect = new Rect(frame.RenderSize);
            mask.RadiusX = mask.RadiusY = max ? 0 : radius;
            outline.Visibility = max ? Visibility.Collapsed : Visibility.Visible;
        }
        frame.SizeChanged += (_, _) => UpdateCorners();
        StateChanged += (_, _) => UpdateCorners();
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48, ResizeBorderThickness = new(6), GlassFrameThickness = new(0),
            CornerRadius = new(0), UseAeroCaptionButtons = false
        });
        SourceInitialized += (_, _) => ((HwndSource)PresentationSource.FromVisual(this)).AddHook(MaximizeWithinWorkArea);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)]
    struct MinMaxInfo { public NativePoint Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }

    [DllImport("user32.dll")]
    static extern nint MonitorFromWindow(nint hwnd, int flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    // Borderless windows otherwise maximize behind the taskbar. Both rectangles
    // use monitor pixels, so no manual DPI conversion is needed.
    static nint MaximizeWithinWorkArea(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int WM_GETMINMAXINFO = 0x24, MONITOR_DEFAULTTONEAREST = 2;
        if (message != WM_GETMINMAXINFO) return 0;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref info)) return 0;
        var bounds = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        bounds.MaxPosition.X = info.Work.Left - info.Monitor.Left;
        bounds.MaxPosition.Y = info.Work.Top - info.Monitor.Top;
        bounds.MaxSize.X = info.Work.Right - info.Work.Left;
        bounds.MaxSize.Y = info.Work.Bottom - info.Work.Top;
        Marshal.StructureToPtr(bounds, lParam, false);
        return 0;
    }
}
