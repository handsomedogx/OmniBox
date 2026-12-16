using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using QRCoder;



partial class Box
{
    static TextBox Field(string value = "", int w = 140) => new() { Text = value, Width = w };
    static TextBox Area(int height) => new() { AcceptsReturn = true, Height = height, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new("Consolas, Microsoft YaHei UI"), Padding = new(12) };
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
        if (id == 19) HistoryHeader(id, () => ShowToolLog(id, ShowHashResult));
        if (id == 19 && files == null)
        {
            FileStart(19);
            return;
        }
        var (left, right) = ToolPanes(id switch { 19 => "源文件", 20 => "二维码内容", 18 => "匹配条件", _ => "输入" },
            id switch { 19 => "校验结果", 20 => "二维码预览", 18 => "匹配结果", _ => "转换结果" });
        var input = Area(280);

        var output = Area(280); output.IsReadOnly = true;
        var pattern = Field("", 1);
        var units = Choice("秒 毫秒");
        void SetTime(DateTimeOffset time, string action, bool save = true)
        {
            var unit = (string)units.SelectedItem;
            input.Text = (unit == "秒" ? time.ToUnixTimeSeconds() : time.ToUnixTimeMilliseconds()).ToString();
            output.Text = ConvertText(17, input.Text, unit, false);
            if (save) RememberTool(17, new(DateTimeOffset.Now, action, input.Text, unit, output.Text));
        }
        if (id == 19)
        {
            Place(left, Row(B("重新选择", () => Pick(19)), T($"共 {files!.Length} 个文件")));
            Place(left, SourceFiles(files, 240));
            output.Height = 296;
        }
        else
        {
            if (id == 18)
            {
                pattern.Width = double.NaN;
                Place(left, T("表达式", 13, Palette.Muted));
                Place(left, pattern, 5);
                input.Height = 210;
            }
            if (id == 17)
            {
                Place(left, Row(T("时间戳单位"), units, B("当前时间", () => SetTime(DateTimeOffset.Now, "当前时间"))));
                input.Height = 55;
                output.Height = 160;
                input.TextChanged += (_, _) => output.Clear();
                SetTime(DateTimeOffset.Now, "", false);
                units.SelectionChanged += (_, _) =>
                {
                    if (!long.TryParse(input.Text, out long value)) return;
                    try
                    {
                        SetTime(units.SelectedIndex == 0 ? DateTimeOffset.FromUnixTimeMilliseconds(value)
                            : DateTimeOffset.FromUnixTimeSeconds(value), "", false);
                    }
                    catch (ArgumentOutOfRangeException) { output.Clear(); }
                };
            }
            if (id != 16) Place(left, HelpText(id switch { 17 => "时间戳或日期时间，如 2026-01-01 12:00:00", 20 => "输入网址或文本", _ => "待匹配文本" }));
            Place(left, input, id == 16 ? 14 : 5);

        }
        if (id == 20)
        {
            var image = new Image { Height = 250 }; byte[]? data = null;
            var empty = T("生成后在这里预览", 14, Palette.Muted);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            input.TextChanged += (_, _) => { empty.Visibility = Visibility.Visible; image.Source = null; data = null; };
            void Generate(bool save)
            {
                try
                {
                    if (input.Text == "") throw new Exception("请输入内容");
                    data = PngByteQRCodeHelper.GetQRCode(input.Text, QRCodeGenerator.ECCLevel.M, 12);
                    image.Source = Picture(data); empty.Visibility = Visibility.Collapsed;
                    if (save) RememberTool(20, new(DateTimeOffset.Now, "生成二维码", input.Text));
                }
                catch (Exception e) { Note(e.Message); }
            }
            HistoryHeader(id, () => ShowToolLog(id, entry => { input.Text = entry.Input; Generate(false); }));
            Place(left, Row(B("生成二维码", () => Generate(true), "Primary")));
            Place(right, new Grid { Height = 316, Children = { image, empty } });
            Place(right, Row(B("保存 PNG", () =>
            {
                if (data == null) { Note("请先生成二维码"); return; }
                var dialog = new SaveFileDialog { Filter = "PNG|*.png", FileName = "QRCode.png" };
                try { if (dialog.ShowDialog() == true) File.WriteAllBytes(dialog.FileName, data); } catch (Exception e) { Note(e.Message); }
            })));
            return;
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
                        RememberTool(19, new(DateTimeOffset.Now, item, $"{files.Length} 个文件 · {Path.GetFileName(files[0])}", Result: output.Text));
                    }
                    else
                    {
                        var result = id == 17 ? ConvertText(id, s, arg, item != names[0])
                            : await Task.Run(() => ConvertText(id, s, arg, item != names[0]));
                        output.Text = result;
                        if (id is 16 or 17 or 18) RememberTool(id, new(DateTimeOffset.Now, item, s, arg, result));
                    }
                }
                catch (Exception e) { output.Text = e.Message; }
                finally { actions.IsEnabled = true; }
            }, item == names[0] ? "Primary" : "Default");
            btn.Margin = new(0, 0, 10, 0); actions.Children.Add(btn);
        }
        var tools = Row(B("复制结果", () => { try { Clipboard.SetText(output.Text); } catch (Exception ex) { Note(ex.Message); } }));
        if (id is 16 or 17 or 18)
        {
            HistoryHeader(id, () => ShowToolLog(id, entry =>
            {
                if (id == 17) units.SelectedItem = entry.Extra;
                if (id == 18) pattern.Text = entry.Extra;
                input.Text = entry.Input;
                output.Text = entry.Result;
            }));
        }
        Place(left, actions);
        Place(right, output);
        Place(right, tools);
        if (id is 16 or 18)
            TrackSize(input, () =>
            {
                output.Height = Math.Clamp(ActualHeight - 315, 270, 1000);
                input.Height = output.Height - (id == 18 ? 100 : 0);
            });
        if (id == 17)
        {
            Add(T("快捷换算", 15, bold: true), 22);
            var quick = new UniformGrid { Columns = 5 };
            void Shortcut(string title, Func<DateTime, DateTime> date)
            {
                var button = B(title, () => SetTime(date(DateTime.Today), title), pad: 4);
                button.Margin = new(3);
                button.FontSize = 13;
                button.FontWeight = FontWeights.SemiBold;
                button.HorizontalContentAlignment = HorizontalAlignment.Center;
                quick.Children.Add(button);
            }
            Shortcut("昨天零点", d => d.AddDays(-1));
            Shortcut("今天零点", d => d);
            Shortcut("明天零点", d => d.AddDays(1));
            Shortcut("本周一零点", d => d.AddDays(-((int)d.DayOfWeek + 6) % 7));
            Shortcut("本月初零点", d => d.AddDays(1 - d.Day));
            Add(quick);
            quick.Margin = new(-3, 7, -3, 0);
        }
    }
    void ShowHashResult(ToolSnapshot entry)
    {
        var panel = new DockPanel();
        var dialog = PickerWindow($"历史校验值 · {entry.Action}", 700, 535, panel);
        var text = Area(220);
        text.Height = double.NaN;
        text.Text = entry.Result;
        text.IsReadOnly = true;
        var query = Field("", 290);
        var match = T("", 13, Palette.Muted);
        var lines = entry.Result.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        query.TextChanged += (_, _) =>
        {
            var hash = query.Text.Trim();
            int i = Array.FindIndex(lines, s => s.Equals(hash, StringComparison.OrdinalIgnoreCase));
            match.Text = hash == "" ? "" : i >= 1 && i % 2 == 1 ? "匹配 · " + Path.GetFileName(lines[i - 1]) : "不匹配";
            match.ToolTip = match.Text;
        };
        var copy = B("复制结果", () => { try { Clipboard.SetText(entry.Result); } catch (Exception e) { Note(e.Message); } });
        var bottom = new StackPanel { Children = { Row(T("待校验值"), query, copy), match }, Margin = new(0, 10, 0, 0) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        panel.Children.Add(bottom);
        panel.Children.Add(text);
        dialog.ShowDialog();
    }
}
