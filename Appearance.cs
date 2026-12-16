using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

partial class Box
{
    // Keys shared with Themes/Light.xaml and Themes/Dark.xaml.
    static class Palette
    {
        public const string Text = nameof(Text), Secondary = nameof(Secondary), Muted = nameof(Muted);
        public const string Accent = nameof(Accent), Positive = nameof(Positive), Negative = nameof(Negative);
        public const string Purple = nameof(Purple), Amber = nameof(Amber), Teal = nameof(Teal);
        public const string Paper = nameof(Paper), Panel = nameof(Panel), Subtle = nameof(Subtle);
        public const string Tint = nameof(Tint), Outline = nameof(Outline), Focus = nameof(Focus);
        public const string Added = nameof(Added), Removed = nameof(Removed);
    }

    static bool DarkMode { get; set; }
    static string AppearancePath => Path.Combine(store, "theme");
    static bool ReadDarkMode()
    {
        try { return File.Exists(AppearancePath) && File.ReadAllText(AppearancePath).Trim() == "dark"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // Code-built views stay alive in navigation history. Recolor their shared brushes
    // in place so switching appearance preserves editor instances and undo stacks.
    static readonly Dictionary<string, SolidColorBrush> liveBrushes = new();
    static SolidColorBrush C(string name)
    {
        if (name == "Transparent") return Brushes.Transparent;
        if (name.StartsWith('#')) return new SolidColorBrush((Color)ColorConverter.ConvertFromString(name));
        if (!liveBrushes.TryGetValue(name, out var brush))
        {
            brush = ((SolidColorBrush)Application.Current.FindResource(name)).CloneCurrentValue();
            liveBrushes.Add(name, brush);
        }
        return brush;
    }

    static ResourceDictionary? appearance;
    static string ArtworkKey(int id) => $"ToolArtwork{id}";
    static void ApplyAppearance(bool dark)
    {
        var app = Application.Current;
        DarkMode = dark;
#pragma warning disable WPF0001
        app.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        var mode = dark ? "Dark" : "Light";
        static ResourceDictionary Theme(string file) => new()
        {
            Source = new Uri($"pack://application:,,,/Themes/{file}.xaml")
        };
        var palette = Theme(mode);
        var next = new ResourceDictionary();
        next.MergedDictionaries.Add(palette);
        next.MergedDictionaries.Add(Theme("Artwork" + mode));
        next["BrandMarkArt"] = BrandMark();
        for (int i = 0; i < labels.Length; i++)
        {
            var art = ToolArtwork(i);
            next[ArtworkKey(i)] = art;
            next[ArtworkKey(i) + "Brush"] = new ImageBrush(art) { Stretch = Stretch.Uniform };
        }

        var resources = app.Resources.MergedDictionaries;
        if (appearance == null)
        {
            resources.Add(next);
            resources.Add(Theme("Controls"));
        }
        else resources[resources.IndexOf(appearance)] = next;
        appearance = next;
        foreach (var (key, brush) in liveBrushes)
            brush.Color = ((SolidColorBrush)palette[key]).Color;
    }

    void SetDarkMode(bool dark)
    {
        if (DarkMode == dark) return;
        ApplyAppearance(dark);
        try { File.WriteAllText(AppearancePath, dark ? "dark" : "light"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note("已切换外观，但无法保存偏好。\n" + e.Message);
        }
        double offset = scroll.VerticalOffset;
        Home(6);
        int version = navigationVersion;
        Dispatcher.InvokeAsync(() =>
        {
            if (version == navigationVersion) scroll.ScrollToVerticalOffset(offset);
        }, DispatcherPriority.Loaded);
    }
}
