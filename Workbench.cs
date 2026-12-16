using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

partial class Box
{
    static readonly int[] DefaultTools = [0, 2, 3, 4, 5, 6, 15, CurrencyTool];
    readonly ResourceDictionary workbenchStyles = new() { Source = new Uri("pack://application:,,,/ToolCard.xaml") };
    static string FavoritesPath => Path.Combine(store, "favorites.json");

    static Image ToolImage(int id, double height)
    {
        var image = new Image { Height = height, Stretch = Stretch.Uniform };
        image.SetResourceReference(Image.SourceProperty, ArtworkKey(id));
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    static int[] Favorites()
    {
        try
        {
            if (File.Exists(FavoritesPath) && JsonSerializer.Deserialize<int[]>(File.ReadAllText(FavoritesPath)) is { } ids)
            {
                var valid = ids.Where(i => i >= 0 && i < labels.Length).Distinct().Take(DefaultTools.Length).ToArray();
                if (valid.Length > 0) return valid;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return DefaultTools;
    }

    void OpenTool(int id)
    {
        if (id == 7) OpenSpeechPreferences();
        else if (id == 8) OpenOutput();
        else Tool(id, null);
    }

    Button ToolTile(int id, FrameworkElement content)
    {
        var button = new Button
        {
            Content = content, Style = (Style)workbenchStyles["ToolCard"], Foreground = C(Palette.Accent),
            HorizontalContentAlignment = HorizontalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new(0), BorderBrush = Brushes.Transparent, ToolTip = hints[id]
        };
        AutomationProperties.SetName(button, labels[id]);
        button.Click += (_, _) => OpenTool(id);
        return button;
    }

    Button FileTray(int id)
    {
        var hint = id switch
        {
            < 0 => "自动匹配工具，支持批量处理",
            19 or 22 => "支持任意本地文件",
            _ => string.Join("  ", Allowed(id)).ToUpperInvariant()
        };
        var tray = new Button
        {
            Style = (Style)workbenchStyles["FileTray"], BorderBrush = Brushes.Transparent,
            AllowDrop = true, MaxWidth = 1340,
            Content = new TextBlock { Text = hint, Foreground = C(Palette.Secondary), TextWrapping = TextWrapping.Wrap, FontSize = id < 0 ? 18 : 14 }
        };
        AutomationProperties.SetName(tray, "拖入文件，或点击选择文件");
        tray.Click += (_, _) => Pick(id);
        tray.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            double width = e.NewSize.Width;
            tray.Height = width * 315 / 1464;
            tray.FontSize = Math.Clamp(width / 29, 27, 41);
        };
        var accent = C(Palette.Accent);
        tray.AddHandler(DragDrop.DragOverEvent, new DragEventHandler((_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) tray.BorderBrush = accent;
        }), true);
        tray.DragLeave += (_, _) => tray.BorderBrush = Brushes.Transparent;
        tray.AddHandler(DragDrop.DropEvent, new DragEventHandler((_, _) => tray.BorderBrush = Brushes.Transparent), true);
        return tray;
    }

    void DropBox(int id) => Add(FileTray(id), 22);

    void Workbench()
    {
        page.Margin = new(27, 22, 27, 16);
        page.MaxWidth = 1340;
        Add(FileTray(-1), 0);

        var title = new DockPanel();
        var custom = B(Row(Glyph("\uE9E9", 16, Palette.Text), T("自定义", 14)), CustomizeTools, "Transparent", 6);
        custom.Padding = new(6, 4, 2, 4);
        AutomationProperties.SetName(custom, "自定义常用工具");
        DockPanel.SetDock(custom, Dock.Right);
        title.Children.Add(custom);
        title.Children.Add(T("常用工具", 22, bold: true));
        Add(title, 23);

        var shortcuts = new UniformGrid { Columns = DefaultTools.Length, Rows = 1 };
        var images = new List<Image>();
        foreach (var id in Favorites())
        {
            var image = ToolImage(id, 92);
            images.Add(image);
            var label = T(labels[id], 15, bold: true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new(0, 4, 0, 0);
            var tile = ToolTile(id, new StackPanel { Children = { image, label } });
            tile.Margin = new(0);
            tile.Height = double.NaN;
            tile.Padding = new(0, 5, 0, 4);
            shortcuts.Children.Add(tile);
        }
        Add(shortcuts, 9);
        shortcuts.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            foreach (var image in images) image.Height = Math.Min(e.NewSize.Width / 11, 108);
        };
        AddRecentTasks();
        if (!MediaAvailable()) MediaPrompt();
    }

    void ToolCatalog(int id)
    {
        int group = id == CatalogScreen ? 0 : id;
        Add(T("全部工具", 25, bold: true), 0);
        var filters = new WrapPanel();
        foreach (var index in new[] { 0, 1, 2, 3, 4, 7, 8, AiCategory })
        {
            var selected = index == group;
            var filter = B(index == 0 ? "全部" : categories[index],
                () => Home(index == 0 ? CatalogScreen : index), selected ? "Primary" : "Transparent");
            filter.Padding = new(13, 7, 13, 7);
            filter.Margin = new(0, 0, 4, 5);
            filters.Children.Add(filter);
        }
        Add(filters, 16);
        var grid = new UniformGrid { Columns = 3 };
        grid.SizeChanged += (_, e) => grid.Columns = Math.Clamp((int)(e.NewSize.Width / 245), 3, 6);
        foreach (int tool in groups[group])
        {
            var panel = new DockPanel();
            var art = ToolImage(tool, 47);
            art.Width = 57;
            art.Margin = new(0, 0, 12, 0);
            panel.Children.Add(art);
            var hint = T(hints[tool], 12, Palette.Muted);
            hint.Margin = new(0, 5, 0, 0);
            panel.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center,
                Children = { T(labels[tool], 15, bold: true), hint } });
            var button = ToolTile(tool, panel);
            button.Height = 88;
            button.BorderBrush = C(Palette.Outline);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new(14, 0, 12, 0);
            grid.Children.Add(button);
        }
        Add(grid);
        grid.Margin = new(-5, 10, -5, 0);
        if (group is not (0 or 7 or AiCategory)) DropBox(group == 8 ? 22 : -1);
    }
}
