using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

partial class Box
{
    static Grid SideBySide(FrameworkElement left, FrameworkElement right, double leftShare = .5)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new() { Width = new(leftShare, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(16) });
        grid.ColumnDefinitions.Add(new() { Width = new(1 - leftShare, GridUnitType.Star) });
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    static void Place(Panel host, FrameworkElement child, int gap = 14)
    {
        child.Margin = new(0, gap, 0, 0);
        host.Children.Add(child);
    }

    static TextBlock HelpText(string value)
    {
        var text = T(value, 13, Palette.Muted);
        text.TextWrapping = TextWrapping.Wrap;
        return text;
    }

    (StackPanel left, StackPanel right) ToolPanes(string leftTitle, string rightTitle, double share = .5)
    {
        StackPanel Pane(string title) => new() { Children = { T(title, 16, bold: true) } };
        var left = Pane(leftTitle);
        var right = Pane(rightTitle);
        Add(SideBySide(UsagePanel(left), UsagePanel(right), share), 20);
        return (left, right);
    }

    static Grid PairFields(string first, TextBox a, string second, TextBox b)
    {
        StackPanel Label(string title, TextBox box)
        {
            box.Width = double.NaN;
            var column = new StackPanel { Children = { T(title, 13, Palette.Secondary) } };
            Place(column, box, 5);
            return column;
        }
        return SideBySide(Label(first, a), Label(second, b));
    }

    static ListBox SourceFiles(string[] files, int height)
    {
        var list = new ListBox { Height = height, ItemsSource = files.Select(Path.GetFileName).ToArray() };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        list.SelectionChanged += (_, _) => list.ToolTip = list.SelectedIndex < 0 ? null : files[list.SelectedIndex];
        return list;
    }

    static void ShowSources(StackPanel host, string[] files, bool images)
    {
        var list = SourceFiles(files, images ? 100 : 230);
        var path = T("", 13, Palette.Muted);
        var preview = new Image { Height = 172, Visibility = Visibility.Collapsed };
        if (images) Place(host, preview);
        if (files.Length > 1 || !images) Place(host, list);
        Place(host, path, 8);
        int version = 0;
        list.SelectionChanged += async (_, _) =>
        {
            int request = ++version;
            if (list.SelectedIndex < 0) return;
            string file = files[list.SelectedIndex];
            path.Text = Path.GetFileName(file);
            path.ToolTip = file;
            if (!images) return;
            preview.Source = null;
            try
            {
                await Task.Delay(100);
                if (version != request) return;
                BitmapImage bitmap;
                try
                {
                    bitmap = await Task.Run(() =>
                    {
                        using var stream = File.OpenRead(file);
                        var thumb = new BitmapImage();
                        thumb.BeginInit();
                        thumb.CacheOption = BitmapCacheOption.OnLoad;
                        thumb.StreamSource = stream;
                        thumb.DecodePixelHeight = 344;
                        thumb.EndInit();
                        thumb.Freeze();
                        return thumb;
                    });
                }
                catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException)
                {
                    bitmap = await LoadFrame(file);
                }
                if (version != request) return;
                preview.Source = bitmap;
                preview.Visibility = Visibility.Visible;
            }
            catch (Exception)
            {
                if (version == request) preview.Visibility = Visibility.Collapsed;
            }
        };
        list.SelectedIndex = 0;
    }

    void FileStart(int id)
    {
        var (left, right) = ToolPanes("选择文件", id == 19 ? "校验方式" : id == 22 ? "重命名规则" : "输出设置");
        var label = T("拖入文件，或点击选择", 16, Palette.Accent, true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var icon = Glyph("\uE898", 36, Palette.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Margin = new(0, 0, 0, 14);
        var content = new StackPanel { Children = { icon, label } };
        var choose = B(content, () => Pick(id), Palette.Tint);
        choose.Height = 194;
        choose.HorizontalContentAlignment = HorizontalAlignment.Center;
        Place(left, choose);
        Place(left, HelpText(id is 19 or 22 ? "支持任意本地文件" : "支持  " + string.Join("  ", Allowed(id)).ToUpperInvariant()));
        if (id == 19)
        {
            Place(right, HelpText("选择文件后可计算 SHA-256、SHA-512 或 MD5，并与已有的校验值比对。"));
        }
        else if (id == 22)
        {
            Place(right, HelpText("选择文件后可设置前缀、后缀、连续编号，或从历史记录中复用规则。"));
            Place(right, HelpText("默认使用 001、002、003… 编号，保留扩展名。确认预览后在原目录重命名。"));
        }
        else
        {
            string types = id switch
            {
                6 when useQwen => "TXT",
                12 => "MP4  /  MP3",
                _ => formats[id].Replace(" ", "  /  ").ToUpperInvariant()
            };
            Place(right, T("可用格式", 13, Palette.Muted));
            Place(right, T(types, 17, Palette.Accent, true), 5);
            Folder(null, right);
        }
    }
}
