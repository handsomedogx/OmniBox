using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

partial class ShellHeader : UserControl
{
    public ShellHeader()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            SearchContent.Width = ActualWidth < 940 ? 108 : 196;
            Hotkey.Visibility = ActualWidth < 940 ? Visibility.Collapsed : Visibility.Visible;
        };
    }
}

partial class Box
{
    readonly ShellHeader header = new();
    const int CatalogScreen = int.MaxValue - 1;
    static bool IsHomePage(int id) => id == CatalogScreen || id >= 0 && id < categories.Length;

    void InstallHeader(DockPanel root)
    {
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        header.Desk.Click += (_, _) => Home(0);
        header.Catalog.Click += (_, _) => Home(CatalogScreen);
        header.Tasks.Click += (_, _) => Home(5);
        header.Settings.Click += (_, _) => Home(6);
        header.Search.Click += (_, _) => SearchTools();
        header.Back.Click += (_, _) => Navigate(false);
        header.Forward.Click += (_, _) => Navigate(true);
        header.Minimize.Click += (_, _) => SystemCommands.MinimizeWindow(this);
        header.Maximize.Click += (_, _) =>
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
            else SystemCommands.MaximizeWindow(this);
        };
        header.Quit.Click += (_, _) => Close();
        StateChanged += (_, _) =>
        {
            var max = WindowState == WindowState.Maximized;
            header.Maximize.Content = max ? "\uE923" : "\uE922";
            header.Maximize.ToolTip = max ? "还原" : "最大化";
            AutomationProperties.SetName(header.Maximize, (string)header.Maximize.ToolTip);
        };
    }

    void DrawNav(int id)
    {
        header.Desk.Tag = id == 0 ? "active" : null;
        header.Tasks.Tag = id == 5 ? "active" : null;
        header.Catalog.Tag = id is not (0 or 5 or 6) ? "active" : null;
        header.Settings.Background = C(id == 6 ? Palette.Tint : "Transparent");
        header.Back.Visibility = past.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        header.Forward.Visibility = future.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
