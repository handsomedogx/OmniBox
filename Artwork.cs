using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Box
{
    static readonly Dictionary<(string, bool), BitmapSource> artworkCache = new();

    static BitmapSource ToolArtwork(int id) => ToolArtwork(id, DarkMode);
    static BitmapSource ToolArtwork(int id, bool dark) => Artwork($"Tool{id}", dark);
    static BitmapSource BrandMark() => Artwork("Mark", DarkMode);

    static BitmapSource Artwork(string name, bool dark)
    {
        var key = (name, dark);
        if (artworkCache.TryGetValue(key, out var cached)) return cached;
        var original = new BitmapImage(new Uri($"pack://application:,,,/Assets/Workbench/{name}.png"));
        BitmapSource image = dark ? KnockOutPaper(original, name) : original;
        image.Freeze();
        return artworkCache[key] = image;
    }

    // The icon sheet was drawn on white. Mask only the light region connected
    // to its outside edges, keeping the white highlights and lettering inside.
    static BitmapSource KnockOutPaper(BitmapSource source, string name)
    {
        var image = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int w = image.PixelWidth, h = image.PixelHeight;
        var pixels = new byte[w * h * 4];
        image.CopyPixels(pixels, w * 4, 0);
        var queue = new Queue<int>();
        var visited = new bool[w * h];
        // These icons include pale photo frames with very little contrast.
        int tolerance = name is "Tool13" or "Tool14" ? 3 : 14;
        void Visit(int i)
        {
            if (visited[i]) return;
            visited[i] = true;
            int p = i * 4;
            int low = Math.Min(pixels[p], Math.Min(pixels[p + 1], pixels[p + 2]));
            // Keep the silver scissors and lower photo rim out of the floor shadow.
            double x = i % w / (double)w, y = i / w / (double)h;
            bool highlight = name switch
            {
                "Tool0" => Math.Pow((x - .48) * 10, 2) + Math.Pow((y - .79) * 9, 2) < 1,
                "Tool1" => Math.Pow((x - .69) * 5.8, 2) + Math.Pow((y - .80) * 10, 2) < 1,
                "Tool3" => y < .79 + .07 * x && x is > .26 and < .80,
                _ => false
            };
            double floor = highlight ? 0 : Math.Clamp((y - .70) * 6, 0, 1);
            double opacity = (252 - low) / (tolerance + 120 * floor);
            if (opacity >= 1) return;
            pixels[p + 3] = (byte)(255 * Math.Pow(Math.Max(0, opacity), 1.7));
            queue.Enqueue(i);
        }
        for (int x = 0; x < w; x++) { Visit(x); Visit(w * (h - 1) + x); }
        for (int y = 0; y < h; y++) { Visit(y * w); Visit(y * w + w - 1); }
        while (queue.TryDequeue(out int i))
        {
            if (i % w > 0) Visit(i - 1);
            if (i % w < w - 1) Visit(i + 1);
            if (i >= w) Visit(i - w);
            if (i < w * (h - 1)) Visit(i + w);
        }
        // The QR glyph is printed on a white tile. Its pale outer shell also
        // connects to the backdrop, so retain the rounded tile silhouette.
        if (name == "Tool20")
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int dx = Math.Max(0, Math.Abs(x - 133) - 61);
                int dy = Math.Max(0, Math.Abs(y - 115) - 60);
                pixels[4 * (w * y + x) + 3] = (byte)(255 * Math.Clamp(30.5 - Math.Sqrt(dx * dx + dy * dy), 0, 1));
            }
        }
        return BitmapSource.Create(w, h, source.DpiX, source.DpiY, PixelFormats.Bgra32, null, pixels, 4 * w);
    }
}
