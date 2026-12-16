using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;

partial class Box
{
    internal static string[] RenamePlan(string[] files, string prefix, string suffix, string find, string replace, int number, int digits, bool numbered)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return files.Select((file, i) =>
        {
            if (!File.Exists(file)) throw new IOException($"文件不存在  {file}");
            var stem = Path.GetFileNameWithoutExtension(file);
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
    void Rename(string[] files)
    {
        TextBox pre = Field(), post = Field(), find = Field(), replace = Field(), first = Field("1", 72), digits = Field("3", 65);
        var index = new CheckBox { Content = "末尾编号", VerticalAlignment = VerticalAlignment.Center };
        Add(Row(B("重新选择", () => Pick(22)), T($"{files.Length} 个文件   ·   在原目录修改，保留扩展名")));
        Add(Row(T("前缀"), pre, T("后缀"), post)); Add(Row(T("查找"), find, T("替换"), replace));
        Add(Row(index, T("起始"), first, T("位数"), digits));
        var msg = T("", 13, Palette.Amber); Add(msg);
        var preview = new ListBox { Height = 245 }; Add(preview);
        string[] Plan()
        {
            int n = 1, d = 3;
            if (index.IsChecked == true && (!int.TryParse(first.Text, out n) || n < 0 || !int.TryParse(digits.Text, out d) || d < 1 || d > 10)) throw new Exception("请输入非负起始编号和 1 到 10 位数字");
            return RenamePlan(files, pre.Text, post.Text, find.Text, replace.Text, n, d, index.IsChecked == true);
        }
        void Refresh()
        {
            try
            {
                var dst = Plan();
                preview.ItemsSource = files.Select((f, i) => Path.GetFileName(f) + "     →     " + Path.GetFileName(dst[i])).ToArray();
                msg.Text = "预览   ·   将修改 " + files.Where((f, i) => dst[i] != f).Count() + " 个文件";
            }
            catch (Exception e) { preview.ItemsSource = null; msg.Text = e.Message; }
        }
        foreach (var field in new[] { pre, post, find, replace, first, digits }) field.TextChanged += (_, _) => Refresh();
        index.Click += (_, _) => Refresh(); Refresh();
        Add(B("确认重命名", () =>
        {
            try
            {
                var dst = Plan(); int count = files.Where((f, i) => dst[i] != f).Count();
                if (count == 0) { Note("尚未更改文件名"); return; }
                if (MessageBox.Show($"将直接修改 {count} 个原文件的名称。确定继续？", "批量重命名", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                ApplyRename(files, dst); Note($"已重命名 {count} 个文件"); Tool(22, dst);
            }
            catch (Exception e) { Note(e.Message); }
        }, "Primary"));
    }
}
