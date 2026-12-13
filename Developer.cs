using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using QRCoder;



partial class Box
{
    static TextBox Field(string value = "", int w = 140) => new() { Background = C("#252936"), Foreground = C("#F0F2FF"), Text = value, Width = w };
    static TextBox Area(int height) => new() { Background = C("#252936"), Foreground = C("#F0F2FF"), AcceptsReturn = true, Height = height, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new("Consolas, Microsoft YaHei UI"), Padding = new(12) };
    static BitmapImage Picture(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var pic = new BitmapImage(); pic.BeginInit(); pic.CacheOption = BitmapCacheOption.OnLoad; pic.StreamSource = stream; pic.EndInit(); pic.Freeze(); return pic;
    }
    internal static string ConvertText(int id, string s, string pattern, bool alternate)
    {
        switch (id)
        {
            case 15:
                using (var json = JsonDocument.Parse(s)) return JsonSerializer.Serialize(json.RootElement, new JsonSerializerOptions { WriteIndented = !alternate, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            case 16: return alternate ? new UTF8Encoding(false, true).GetString(Convert.FromBase64String(s)) : Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
            case 17:
                if (alternate)
                {
                    var d = DateTimeOffset.Parse(s);
                    return $"秒    {d.ToUnixTimeSeconds()}\n毫秒  {d.ToUnixTimeMilliseconds()}";
                }
                var n = long.Parse(s);
                var t = pattern == "毫秒" ? DateTimeOffset.FromUnixTimeMilliseconds(n) : DateTimeOffset.FromUnixTimeSeconds(n);
                return $"本地  {t.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff zzz}\nUTC   {t.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}";
            case 18:
                if (pattern == "") throw new Exception("请输入正则表达式");
                var matches = Regex.Matches(s, pattern, alternate ? RegexOptions.IgnoreCase : RegexOptions.None, TimeSpan.FromMilliseconds(500)).Take(1001).ToList();
                return $"匹配 {Math.Min(matches.Count, 1000)} 项" + (matches.Count > 1000 ? "（只显示前 1000 项）" : "") + "\n" + string.Join("\n", matches.Take(1000).Select(m => $"[{m.Index}, {m.Index + m.Length})  {m.Value}"));
            case 21: return Report(s, pattern, Compare(s, pattern));
            default: throw new Exception();
        }
    }
    internal static async Task<string> HashFile(string file, string item)
    {
        using var f = File.OpenRead(file);
        using HashAlgorithm hash = item == "MD5" ? MD5.Create() : item == "SHA-512" ? SHA512.Create() : SHA256.Create();
        return Convert.ToHexString(await hash.ComputeHashAsync(f));
    }
    void Developer(int id, string[]? files)
    {
        if (id == 19 && files == null) { DropBox(19); return; }
        var input = Area(152);

        var output = Area(225); output.IsReadOnly = true;
        var pattern = Field("", 390);
        var units = Choice("秒 毫秒");
        if (id == 19)
        {
            Add(Row(B("重新选择", () => Pick(19)), T($"共 {files!.Length} 个文件"))); output.Height = 360;
        }
        else
        {
            if (id == 18) Add(Row(T("表达式"), pattern));
            if (id == 17)
            {
                void Now() => input.Text = (units.SelectedIndex == 0 ? DateTimeOffset.Now.ToUnixTimeSeconds() : DateTimeOffset.Now.ToUnixTimeMilliseconds()).ToString();
                Add(Row(T("时间戳单位"), units, B("当前时间", Now))); Now(); units.SelectionChanged += (_, _) => Now(); input.Height = 55;
            }
            Add(T(id switch { 17 => "输入时间戳或日期时间，如 2026-01-01 12:00:00", 20 => "输入网址或文本", _ => "输入" }));
            Add(input, 5);

        }
        if (id == 20)
        {
            var image = new Image { Height = 250 }; byte[]? data = null;
            input.TextChanged += (_, _) => { image.Source = null; data = null; };
            Add(Row(B("生成二维码", () =>
            {
                try { if (input.Text == "") throw new Exception("请输入内容"); data = PngByteQRCodeHelper.GetQRCode(input.Text, QRCodeGenerator.ECCLevel.M, 12); image.Source = Picture(data); }
                catch (Exception e) { Note(e.Message); }
            }, "#5268D9"), B("保存 PNG", () =>
            {
                if (data == null) { Note("请先生成二维码"); return; }
                var dialog = new SaveFileDialog { Filter = "PNG|*.png", FileName = "QRCode.png" };
                try { if (dialog.ShowDialog() == true) File.WriteAllBytes(dialog.FileName, data); } catch (Exception e) { Note(e.Message); }
            }))); Add(image); return;
        }
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        string[] names = id switch { 15 => ["格式化", "压缩"], 16 => ["编码", "解码"], 17 => ["转日期时间", "转时间戳"], 18 => ["测试匹配", "忽略大小写"], 19 => ["SHA-256", "SHA-512", "MD5"], _ => ["对比文本"] };
        foreach (var item in names)
        {
            var btn = B(item, async () =>
            {
                actions.IsEnabled = false;
                try
                {
                    string s = input.Text, arg = id == 17 ? units.Text : pattern.Text;
                    output.Text = "处理中…";
                    if (id == 19)
                    {
                        var results = new StringBuilder();
                        foreach (var file in files!)
                        {
                            results.AppendLine(file).AppendLine(await HashFile(file, item)).AppendLine();
                        }
                        output.Text = results.ToString();
                    }
                    else output.Text = await Task.Run(() => ConvertText(id, s, arg, item != names[0]));
                }
                catch (Exception e) { output.Text = e.Message; }
                finally { actions.IsEnabled = true; }
            }, item == names[0] ? "#5268D9" : "#282B36");
            btn.Margin = new(0, 0, 10, 0); actions.Children.Add(btn);
        }
        actions.Children.Add(B("复制结果", () => { try { Clipboard.SetText(output.Text); } catch (Exception ex) { Note(ex.Message); } }));
        Add(actions); Add(output);
    }
}



