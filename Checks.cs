using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows;
using QRCoder;

partial class Box
{
    internal static async Task CheckExtras(string src)
    {
        var dir = Directory.CreateDirectory(Path.Combine(src, Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(src, "check-path.txt"), dir);
        string png = Path.Combine(src, "test.png"), mp4 = Path.Combine(src, "portrait.mp4");
        await Engine.Execute(new(9, png, dir, "ico"));
        await Engine.Execute(new(10, png, dir, "png", Filter: "crop=w=iw*0.5:h=ih*0.5:x=iw*0.25:y=ih*0.25:exact=1"));
        await Engine.Execute(new(11, mp4, dir, "gif", 1, 3, Width: 240));
        await Engine.Execute(new(12, mp4, dir, "mp4", Volume: 50));
        await Engine.Execute(new(12, Path.Combine(src, "test.wav"), dir, "wav", Volume: 0));
        await Engine.Execute(new(0, mp4, dir, "mp4", Ranges: [(4, 6), (1, 2), (1.5, 3)]));
        await Engine.Execute(new(1, mp4, dir, "wav", Delete: true, Ranges: [(4, 6), (1, 2), (1.5, 3)]));
        var pdf = await Engine.Execute(new(14, png, dir, "pdf", Pages: [png, png]));
        var page = await Engine.Execute(new(13, pdf, dir, "png", Width: 150));
        if (!File.Exists(Path.Combine(Path.GetDirectoryName(page)!, "page-0002.png"))) throw new Exception("pdf");
        if (ConvertText(15, "{ \"value\":1 }", "", true) != "{\"value\":1}" ||
           ConvertText(16, ConvertText(16, "中文", "", false), "", true) != "中文" ||
           !ConvertText(17, "0", "秒", false).Contains("1970") ||
           !ConvertText(18, "a12", "[0-9]+", false).Contains("12") ||
           !ConvertText(21, "a", "b", false).Contains("+ b")) throw new Exception("dev");
        File.WriteAllBytes(Path.Combine(dir, "qr.png"), PngByteQRCodeHelper.GetQRCode("中文", QRCodeGenerator.ECCLevel.M, 12));
        var inputs = new[] { Path.Combine(dir, "a.txt"), Path.Combine(dir, "b.txt") }; foreach (var f in inputs) File.WriteAllText(f, f);
        try { RenamePlan(inputs, "", "", "a", "b", 0, 1, false); throw new Exception("collision"); } catch (IOException) { }
        ApplyRename(inputs, RenamePlan(inputs, "新_", "", "", "", 1, 3, true));
        var empty = Path.Combine(dir, "empty.txt"); File.WriteAllBytes(empty, []);
        if (await HashFile(empty, "SHA-256") != "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855") throw new Exception("hash");
        File.WriteAllText(Path.Combine(dir, "passed.txt"), "OK");
    }
    public async Task CheckUI(string src)
    {
        try
        {
            Home(7); Home(8); Home(0); Tool(15, null); await Task.Delay(150); await CheckInline(src);
            jsonDraft = JsonTransform("格式化", JsonDemo, 2);
            Tool(15, null); await Task.Delay(500); UpdateLayout();
            var shot = new RenderTargetBitmap((int)((FrameworkElement)Content).ActualWidth, (int)((FrameworkElement)Content).ActualHeight, 96, 96, PixelFormats.Pbgra32);
            shot.Render((Visual)Content); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(shot)); using (var output = File.Create(Path.Combine(src, "json.png"))) png.Save(output);
            if (JsonTransform("去除转义", JsonTransform("添加转义", jsonDraft, 2), 2) != jsonDraft || JsonTransform("去除转义", "{\\\"x\\\":1}", 2) != "{\"x\":1}") throw new Exception("escape");
            for (int i = 15; i <= 22; i++) Tool(i, [Path.Combine(src, "test.png")]);
            StartPage(10);
            await Edit(0, [Path.Combine(src, "portrait.mp4")]);
            await Task.Delay(800);
            var fields = System.Windows.LogicalTreeHelper.GetChildren(page).OfType<System.Windows.Controls.Grid>().First();
            var side = (System.Windows.Controls.StackPanel)fields.Children[1];
            ((System.Windows.Controls.TextBox)((System.Windows.Controls.StackPanel)side.Children[2]).Children[0]).Text = "00:00:01.500";
            ((System.Windows.Controls.TextBox)((System.Windows.Controls.StackPanel)side.Children[4]).Children[0]).Text = "00:00:05.000";
            var toolbar = page.Children.OfType<System.Windows.Controls.StackPanel>().First(p => p.Children[0] is System.Windows.Controls.ComboBox);
            ((System.Windows.Controls.Button)toolbar.Children[1]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            ((System.Windows.Controls.TextBox)((System.Windows.Controls.StackPanel)side.Children[2]).Children[0]).Text = "00:00:05.700";
            await Task.Delay(200); UpdateLayout();
            var bmp = new RenderTargetBitmap((int)ContentElementWidth(), (int)((FrameworkElement)Content).ActualHeight, 96, 96, PixelFormats.Pbgra32);
            double ContentElementWidth() => ((FrameworkElement)Content).ActualWidth;
            bmp.Render((Visual)Content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = File.Create(Path.Combine(src, "editor.png")); encoder.Save(stream);
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(src, "ui-error.txt"), ex.ToString()); }
        Close();
    }
}




