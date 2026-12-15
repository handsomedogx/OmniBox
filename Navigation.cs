using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

partial class Box
{
    // Keep the actual editor controls so undo stacks, selections and form values survive a visit.
    sealed record Visit(int Id, double Offset, StackPanel? View, DispatcherTimer? Clock,
        Action<KeyEventArgs>? Keys, Action<string>? Import, Action? Resume, Action? Rebuild);
    readonly List<Visit> past = [], future = [];
    Action? resumeView, leaveView, rebuildView;
    int navigationVersion;
    void EnableNavigation()
    {
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2)) return;
            e.Handled = true;
            Navigate(e.ChangedButton == MouseButton.XButton2);
        };
        PreviewMouseUp += (_, e) => { if (e.ChangedButton is MouseButton.XButton1 or MouseButton.XButton2) e.Handled = true; };
        PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.BrowserBack or Key.BrowserForward ||
               (Keyboard.Modifiers == ModifierKeys.Alt && key is Key.Left or Key.Right))
            {
                e.Handled = true;
                if (!e.IsRepeat) Navigate(key is Key.BrowserForward or Key.Right);
            }
            else shortcut?.Invoke(e);
        };
        foreach (var command in new[] { NavigationCommands.BrowseBack, NavigationCommands.BrowseForward })
        {
            CommandBindings.Add(new CommandBinding(command, (_, e) => { e.Handled = true; Navigate(command == NavigationCommands.BrowseForward); }, (_, e) => { e.CanExecute = true; e.Handled = true; }));
        }
    }
    void NavigationButtons()
    {
        Button Arrow(bool forward)
        {
            var b = B(Glyph(forward ? "\uE72A" : "\uE72B", 14), () => Navigate(forward), "#20232D");
            b.ToolTip = forward ? "前进  ·  鼠标侧键 2 / Alt + →" : "后退  ·  鼠标侧键 1 / Alt + ←";
            b.IsEnabled = (forward ? future : past).Count > 0;
            b.Opacity = b.IsEnabled ? 1 : .35; b.Width = 65; b.Padding = new(0, 6, 0, 6);
            b.HorizontalContentAlignment = HorizontalAlignment.Center; return b;
        }
        var buttons = Row(Arrow(false), Arrow(true)); buttons.Margin = new(4, 0, 0, 10); nav.Children.Add(buttons);
    }
    Visit Leave()
    {
        var id = screen;
        Action? rebuild = id >= 0 && id < categories.Length ? () => Home(id) : rebuildView;
        var visit = rebuild != null ? new Visit(id, scroll.VerticalOffset, null, null, null, null, null, rebuild)
            : new Visit(id, scroll.VerticalOffset, page, timer, shortcut, jsonImport, resumeView, null);
        leaveView?.Invoke();
        leaveView = resumeView = rebuildView = null;
        timer.Stop(); player?.Close(); player = null; shortcut = null; jsonImport = null;
        return visit;
    }
    void Attach(int id, Visit? visit = null)
    {
        screen = id;
        page = visit?.View ?? new StackPanel { Margin = new(30, 26, 30, 24) };
        timer = visit?.Clock ?? new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        shortcut = visit?.Keys; jsonImport = visit?.Import; resumeView = visit?.Resume;
        scroll.Content = page;
        scroll.ScrollToTop();
        DrawNav(id);
        navigationVersion++;
        resumeView?.Invoke();
    }
    void StartPage(int id)
    {
        if (screen >= 0)
        {
            var previous = Leave();
            if (screen != id || id >= categories.Length)
            {
                past.Add(previous);
                if (past.Count > 12) past.RemoveAt(0);
                future.Clear();
            }
        }
        Attach(id);
    }
    void Navigate(bool forward)
    {
        var from = forward ? future : past;
        var to = forward ? past : future;
        if (from.Count == 0) return;
        var visit = from[^1]; from.RemoveAt(from.Count - 1);
        to.Add(Leave());
        if (visit.Rebuild != null) { screen = -1; visit.Rebuild(); }
        else Attach(visit.Id, visit);
        int version = navigationVersion;
        Dispatcher.InvokeAsync(() => { if (version == navigationVersion) scroll.ScrollToVerticalOffset(visit.Offset); }, DispatcherPriority.Loaded);
    }
    void TrackSize(FrameworkElement element, Action resize)
    {
        SizeChangedEventHandler handler = (_, _) => resize();
        element.Loaded += (_, _) => { SizeChanged -= handler; SizeChanged += handler; resize(); };
        element.Unloaded += (_, _) => SizeChanged -= handler;
        resize();
    }
}
