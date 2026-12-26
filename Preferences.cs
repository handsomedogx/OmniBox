using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Box
{
    enum PreferenceTab { General, Speech, Components, About }
    StackPanel? preferenceSection;

    void Preferences() => ShowPreferences(PreferenceTab.General);
    void OpenSpeechPreferences() => SwitchPreferences(PreferenceTab.Speech);

    void SwitchPreferences(PreferenceTab tab)
    {
        StartPage(6);
        ShowPreferences(tab);
    }

    void ShowPreferences(PreferenceTab selected)
    {
        rebuildView = () => SwitchPreferences(selected);
        page.MaxWidth = 1100;
        Add(T("设置", 26, bold: true), 0);
        var menu = new StackPanel { Width = 166, Margin = new(0, 0, 24, 0) };
        var content = new StackPanel();
        Add(new DockPanel { Children = { menu, content } }, 21);
        void Tab(PreferenceTab tab, string icon, string title)
        {
            bool active = selected == tab;
            var color = active ? Palette.Accent : Palette.Secondary;
            var label = Row(Glyph(icon, 17, color), T(title, 15, color, active));
            var button = B(label, () => SwitchPreferences(tab), active ? Palette.Tint : "Transparent");
            button.Margin = new(0, 0, 0, 6);
            button.Padding = new(14, 12, 14, 12);
            AutomationProperties.SetName(button, title);
            menu.Children.Add(button);
        }
        Tab(PreferenceTab.General, "\uE713", "常规设置");
        Tab(PreferenceTab.Speech, "\uE720", "语音模型");
        Tab(PreferenceTab.Components, "\uE74C", "本地组件");
        Tab(PreferenceTab.About, "\uE946", "关于 OmniBox");

        // Reuse the same controls and callbacks as the media and speech tools.
        void Section(Action render)
        {
            var panel = new StackPanel();
            preferenceSection = panel;
            try { render(); }
            finally { preferenceSection = null; }
            if (panel.Children.Count > 0 && panel.Children[0] is FrameworkElement first)
                first.Margin = new(0);
            content.Children.Add(new Border
            {
                Background = C(Palette.Paper), BorderBrush = C(Palette.Outline), BorderThickness = new(1),
                CornerRadius = new(15), Padding = new(21, 18, 21, 20), Margin = new(0, 0, 0, 16), Child = panel
            });
        }

        switch (selected)
        {
            case PreferenceTab.General:
                Section(() =>
                {
                    Headline("外观主题", "选择后立即生效，下次打开时沿用。");
                    var themes = new UniformGrid { Columns = 2, Children = { ThemeChoice(false), ThemeChoice(true) } };
                    Add(themes, 18);
                    themes.Margin = new(-7, 18, -7, 0);
                });
                Section(() => Folder());
                break;
            case PreferenceTab.Speech:
                Section(() =>
                {
                    Headline("语音模型", "选择本地识别引擎和模型，用于语音转文字。");
                    Models(OpenSpeechPreferences);
                });
                break;
            case PreferenceTab.Components:
                Section(() =>
                {
                    var check = B("重新检测", () => SwitchPreferences(selected));
                    DockPanel.SetDock(check, Dock.Right);
                    Add(new DockPanel { Children = { check, T("媒体组件", 18, bold: true) } });
                    foreach (var tool in new[] { "ffmpeg", "ffprobe" })
                    {
                        string? path = null;
                        try { path = Engine.Bin(tool); }
                        catch (Exception) { /* Missing components use the installation panel below. */ }
                        Component(tool == "ffmpeg" ? "FFmpeg" : "FFprobe", path != null, path);
                    }
                    if (!MediaAvailable()) MediaPrompt();
                });
                Section(() =>
                {
                    Add(T("文档组件", 18, bold: true));
                    Component("Microsoft Word", Type.GetTypeFromProgID("Word.Application") != null, "Word 转 PDF 需要安装桌面版 Word。");
                });
                break;
            case PreferenceTab.About:
                Section(() =>
                {
                    var release = B("查看发布版本", () => Open("https://github.com/handsomedogx/OmniBox/releases"));
                    DockPanel.SetDock(release, Dock.Right);
                    var mark = new Image { Source = BrandMark(), Height = 42 };
                    Add(new DockPanel { Children = { release, Row(mark, T("OmniBox", 23, bold: true), T($"v{AppVersion}   ·   Windows x64", 13, Palette.Muted)) } });
                    var notices = Path.Combine(AppContext.BaseDirectory, "Notices");
                    if (Directory.Exists(notices)) Add(B("查看第三方许可", () => Open(notices)));
                });
                Section(() =>
                {
                    Headline("本地数据", "设置和任务记录保存在本机。");
                    var open = B("打开数据目录", () => Open(store));
                    DockPanel.SetDock(open, Dock.Right);
                    var path = T(store, 13, Palette.Secondary);
                    path.ToolTip = store;
                    path.Margin = new(0, 0, 12, 0);
                    Add(new DockPanel { Children = { open, path } });
                });
                break;
        }
    }

    void Headline(string title, string description)
    {
        Add(T(title, 18, bold: true), 0);
        Add(T(description, 13, Palette.Muted), 6);
    }

    void Component(string name, bool ready, string? detail)
    {
        var status = T(ready ? "已安装" : "未检测到", 13, ready ? Palette.Positive : Palette.Amber);
        DockPanel.SetDock(status, Dock.Right);
        Add(new DockPanel { Children = { status, T(name, 15, bold: true) } }, 19);
        if (detail == null) return;
        var caption = T(detail, 13, Palette.Muted);
        caption.ToolTip = detail;
        Add(caption, 5);
    }

    Button ThemeChoice(bool dark)
    {
        bool selected = DarkMode == dark;
        string title = dark ? "深色" : "浅色";
        var color = selected ? Palette.Accent : Palette.Secondary;
        var badge = Glyph(selected ? "\uE930" : "\uEA3A", 17, selected ? Palette.Accent : Palette.Muted);
        DockPanel.SetDock(badge, Dock.Right);
        var label = Row(Glyph(dark ? "\uE708" : "\uE706", 16, color), T(title, 15, color, true));
        var footer = new DockPanel { Margin = new(7, 10, 7, 4), Children = { badge, label } };
        var button = B(new StackPanel { Children = { ThemePreview(dark), footer } },
            () => { if (DarkMode != dark) SetDarkMode(dark); }, selected ? Palette.Tint : Palette.Panel);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Padding = new(7);
        button.Margin = new(7, 0, 7, 0);
        button.BorderBrush = C(selected ? Palette.Accent : Palette.Outline);
        AutomationProperties.SetName(button, title);
        AutomationProperties.SetHelpText(button, selected ? "当前主题" : "切换到" + title + "主题");
        return button;
    }

    static FrameworkElement ThemePreview(bool dark)
    {
        // These two mini workbenches must stay light and dark regardless of the host theme.
        var palette = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/Artwork{(dark ? "Dark" : "Light")}.xaml")
        };
        var art = new ImageBrush(new BitmapImage(new Uri("pack://application:,,,/Assets/Workbench/Tray.png")));
        var banner = new Grid { Height = 58, Margin = new(0, 10, 0, 8) };
        banner.Children.Add(new Border { Background = (Brush)palette["TraySurface"], CornerRadius = new(6) });
        banner.Children.Add(new Border
        {
            Width = 168, HorizontalAlignment = HorizontalAlignment.Right, CornerRadius = new(0, 6, 6, 0),
            Background = art, OpacityMask = (Brush)palette["TrayMask"]
        });
        var ink = dark ? "#F1F5FF" : "#17233A";
        var soft = dark ? "#8497BC" : "#9CAECE";
        static Border Bar(double width, double height, string color) => new()
        {
            Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, CornerRadius = new(2), Background = C(color)
        };
        var hint = Bar(70, 3, soft);
        hint.Margin = new(0, 5, 0, 8);
        banner.Children.Add(new StackPanel
        {
            Margin = new(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Children = { Bar(89, 6, ink), hint, Bar(38, 11, "#316BFF") }
        });
        var top = new DockPanel();
        var field = Bar(61, 9, dark ? "#364363" : "#E9EEF7");
        DockPanel.SetDock(field, Dock.Right);
        top.Children.Add(field);
        top.Children.Add(Row(Bar(10, 10, "#316BFF"), Bar(38, 6, ink), Bar(18, 4, "#4879FF"), Bar(18, 4, soft)));
        var tools = new UniformGrid { Columns = 8 };
        foreach (var id in DefaultTools)
            tools.Children.Add(new Image { Source = ToolArtwork(id, dark), Height = 24 });
        var preview = new Border
        {
            Width = 292, CornerRadius = new(6), Padding = new(11, 9, 11, 9), Background = C(dark ? "#151C2D" : "#FEFEFE"),
            Child = new StackPanel { Children = { top, banner, tools } }
        };
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
        return new Viewbox { Child = preview, Stretch = Stretch.Uniform };
    }
}
