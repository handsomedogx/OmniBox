using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using System.Text.Json;

partial class Box
{
    internal static string[] RenamePlan(string[] files, string prefix, string suffix, string find, string replace, int number, int digits, bool numbered, bool keepOriginal = true)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return files.Select((file, i) =>
        {
            if (!File.Exists(file)) throw new IOException($"文件不存在  {file}");
            var stem = keepOriginal ? Path.GetFileNameWithoutExtension(file) : "";
            if (find != "") stem = stem.Replace(find, replace);
            stem = prefix + stem + suffix + (numbered ? checked(number + i).ToString("D" + digits) : "");
            string name = stem + Path.GetExtension(file);
            if (string.IsNullOrWhiteSpace(stem) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith(' ') || name.EndsWith('.') || name.Length > 255 || Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase))
                throw new IOException("无效文件名  " + name);
            var dest = Path.Combine(Path.GetDirectoryName(file)!, name);
            // A case-only rename resolves to the source itself on standard Windows volumes.
            // File.Move still refuses to replace a distinct entry on case-sensitive volumes.
            if (!used.Add(dest) || !StringComparer.OrdinalIgnoreCase.Equals(dest, file) && Path.Exists(dest))
                throw new IOException("名称冲突  " + dest);
            return dest;
        }).ToArray();
    }
    internal static void ApplyRename(string[] files, string[] dest)
    {
        int i = 0;
        try { for (; i < files.Length; i++) if (files[i] != dest[i]) File.Move(files[i], dest[i]); }
        catch (Exception ex)
        {
            var failed = new List<string>();
            while (--i >= 0) if (files[i] != dest[i]) try { File.Move(dest[i], files[i]); } catch { failed.Add(dest[i]); }
            throw new IOException(ex.Message + (failed.Count > 0 ? "\n未能恢复\n" + string.Join("\n", failed) : "\n未保留任何修改"));
        }
    }
    sealed record RenameRule(string Prefix, string Suffix, string Find, string Replace, string Start, string Digits, bool Keep, bool Numbered);

    void Rename(string[]? files, RenameRule? initialRule)
    {
        if (files == null)
        {
            HistoryHeader(22, () => ShowToolLog(22, entry =>
            {
                var choose = new Microsoft.Win32.OpenFileDialog { Title = "选择要套用规则的文件", Multiselect = true };
                if (choose.ShowDialog(this) == true)
                    Tool(22, choose.FileNames, JsonSerializer.Deserialize<RenameRule>(entry.Extra));
            }));
            FileStart(22);
            return;
        }
        TextBox pre = Field(), post = Field(), find = Field(), replace = Field(), first = Field("1", 72), digits = Field("3", 65);
        var keep = new CheckBox { Content = "保留原文件名", VerticalAlignment = VerticalAlignment.Center };
        var index = new CheckBox { Content = "末尾编号", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        var (left, right) = ToolPanes("命名规则", $"重命名预览 · {files.Length} 个文件", .46);
        var header = Row(B("重新选择", () => Pick(22)));
        Place(left, header);
        Place(left, PairFields("前缀", pre, "后缀", post));
        Place(left, keep);
        var substitutions = PairFields("查找", find, "替换", replace);
        Place(left, substitutions, 8);
        Place(left, index);
        Place(left, PairFields("起始", first, "位数", digits), 8);
        Place(left, HelpText("在原目录修改，保留文件扩展名。"));
        var msg = T("", 13, Palette.Amber);
        msg.TextWrapping = TextWrapping.Wrap;
        var preview = new ListBox();
        TrackSize(preview, () => preview.Height = Math.Clamp(ActualHeight - 350, 215, 1000));
        Place(right, preview);
        Place(right, msg);
        string[] Plan()
        {
            int n = 1, d = 3;
            if (index.IsChecked == true && (!int.TryParse(first.Text, out n) || n < 0 || !int.TryParse(digits.Text, out d) || d < 1 || d > 10)) throw new Exception("请输入非负起始编号和 1 到 10 位数字");
            return RenamePlan(files, pre.Text, post.Text, find.Text, replace.Text, n, d, index.IsChecked == true, keep.IsChecked == true);
        }
        bool restoring = false;
        void Refresh()
        {
            if (restoring) return;
            substitutions.IsEnabled = keep.IsChecked == true;
            substitutions.Opacity = substitutions.IsEnabled ? 1 : .5;
            first.IsEnabled = digits.IsEnabled = index.IsChecked == true;
            try
            {
                var dst = Plan();
                preview.ItemsSource = files.Select((f, i) => Path.GetFileName(f) + "     →     " + Path.GetFileName(dst[i])).ToArray();
                msg.Text = "预览   ·   将修改 " + files.Where((f, i) => dst[i] != f).Count() + " 个文件";
            }
            catch (Exception e) { preview.ItemsSource = null; msg.Text = e.Message; }
        }
        foreach (var field in new[] { pre, post, find, replace, first, digits }) field.TextChanged += (_, _) => Refresh();
        keep.Checked += (_, _) => Refresh();
        keep.Unchecked += (_, _) => Refresh();
        index.Click += (_, _) => Refresh(); Refresh();
        void RememberRule()
        {
            var rule = new RenameRule(pre.Text, post.Text, find.Text, replace.Text, first.Text, digits.Text,
                keep.IsChecked == true, index.IsChecked == true);
            string previewName = rule.Prefix + (rule.Keep ? "〔原名〕" : "") + rule.Suffix +
                (rule.Numbered ? rule.Start.PadLeft(int.Parse(rule.Digits), '0') : "");
            if (rule.Keep && rule.Find != "") previewName += $"   ·   {rule.Find} → {rule.Replace}";
            RememberTool(22, new(DateTimeOffset.Now, "重命名规则", previewName, JsonSerializer.Serialize(rule)));
        }
        void Restore(RenameRule rule)
        {
            restoring = true;
            try
            {
                pre.Text = rule.Prefix; post.Text = rule.Suffix;
                find.Text = rule.Find; replace.Text = rule.Replace;
                first.Text = rule.Start; digits.Text = rule.Digits;
                keep.IsChecked = rule.Keep; index.IsChecked = rule.Numbered;
            }
            finally { restoring = false; Refresh(); }
        }
        HistoryHeader(22, () => ShowToolLog(22, entry => Restore(JsonSerializer.Deserialize<RenameRule>(entry.Extra)!)));
        if (initialRule != null) Restore(initialRule);
        Place(right, B("确认重命名", () =>
        {
            try
            {
                var dst = Plan(); int count = files.Where((f, i) => dst[i] != f).Count();
                if (count == 0) { Note("尚未更改文件名"); return; }
                if (MessageBox.Show($"将直接修改 {count} 个原文件的名称。确定继续？", "批量重命名", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                ApplyRename(files, dst); RememberRule(); Note($"已重命名 {count} 个文件"); Tool(22, dst);
            }
            catch (Exception e) { Note(e.Message); }
        }, "Primary"));
    }
}
