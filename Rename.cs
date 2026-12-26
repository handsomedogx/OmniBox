using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using System.Text.Json;

partial class Box
{
    internal static string[] RenamePlan(string[] files, string prefix, string suffix, string find, string replace, int number, int digits, bool numbered, bool keepOriginal = true, int? randomSeed = null)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var random = randomSeed is int seed ? new Random(seed) : null;
        return files.Select((file, i) =>
        {
            if (!File.Exists(file)) throw new IOException($"文件不存在  {file}");
            var stem = keepOriginal ? Path.GetFileNameWithoutExtension(file) : "";
            if (find != "") stem = stem.Replace(find, replace);
            if (numbered && i > 0)
            {
                int step = random?.Next(1, 10) ?? 1;
                if (number > int.MaxValue - step) throw new IOException("编号过大，请减小起始编号。");
                number += step;
            }
            stem = prefix + stem + suffix + (numbered ? number.ToString("D" + digits) : "");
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
    sealed record RenameRule(string Prefix, string Suffix, string Find, string Replace, string Start, string Digits, bool Keep, bool Numbered, bool RandomStep = false);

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
        var removeName = new CheckBox { Content = "删除原文件名（保留扩展名）", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        bool KeepOriginal() => removeName.IsChecked != true;
        var index = new CheckBox { Content = "末尾编号", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        var randomStep = new CheckBox { Content = "随机跳数", ToolTip = "从起始编号开始，每次随机增加 1 到 9", VerticalAlignment = VerticalAlignment.Center };
        int seed = Random.Shared.Next();
        var reroll = new Button { Content = "换一组", Padding = new(9, 6, 9, 6) };
        reroll.SetResourceReference(StyleProperty, "Action");
        string PreviewTitle() => $"重命名预览 · {files.Length} 个文件";
        var (left, right) = ToolPanes("命名规则", PreviewTitle(), .46);
        var header = Row(B("重新选择", () => Pick(22)));
        Place(left, header);
        Place(left, PairFields("前缀", pre, "后缀", post));
        Place(left, removeName);
        var substitutions = PairFields("查找", find, "替换", replace);
        Place(left, substitutions, 8);
        Place(left, Row(index, randomStep, reroll));
        Place(left, PairFields("起始", first, "位数", digits), 8);
        Place(left, HelpText("在原目录修改。要删除原名中的部分文字，请取消勾选，填写“查找”并将“替换”留空。"));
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
            if (!KeepOriginal() && index.IsChecked != true && string.IsNullOrWhiteSpace(pre.Text + post.Text))
                throw new IOException("删除原文件名后，请填写前缀、后缀或开启末尾编号。");
            return RenamePlan(files, pre.Text, post.Text, find.Text, replace.Text, n, d, index.IsChecked == true, KeepOriginal(),
                randomStep.IsChecked == true ? seed : null);
        }
        bool restoring = false;
        void Refresh()
        {
            if (restoring) return;
            substitutions.IsEnabled = KeepOriginal();
            substitutions.Opacity = substitutions.IsEnabled ? 1 : .5;
            first.IsEnabled = digits.IsEnabled = randomStep.IsEnabled = index.IsChecked == true;
            reroll.IsEnabled = randomStep.IsEnabled && randomStep.IsChecked == true && files.Length > 1;
            try
            {
                var dst = Plan();
                preview.ItemsSource = files.Select((f, i) => Path.GetFileName(f) + "     →     " + Path.GetFileName(dst[i])).ToArray();
                msg.Text = "预览   ·   将修改 " + files.Where((f, i) => dst[i] != f).Count() + " 个文件";
            }
            catch (Exception e) { preview.ItemsSource = null; msg.Text = e.Message; }
        }
        page.Tag = (Action<string[]>)(batch =>
        {
            files = batch;
            ((TextBlock)right.Children[0]).Text = PreviewTitle();
            Refresh();
            if (preview.Items.Count > 0) preview.ScrollIntoView(preview.Items[0]);
        });
        foreach (var field in new[] { pre, post, find, replace, first, digits }) field.TextChanged += (_, _) => Refresh();
        removeName.Checked += (_, _) => Refresh();
        removeName.Unchecked += (_, _) => Refresh();
        reroll.Click += (_, _) => { seed = Random.Shared.Next(); Refresh(); };
        randomStep.Checked += (_, _) => Refresh();
        randomStep.Unchecked += (_, _) => Refresh();
        index.Click += (_, _) => Refresh(); Refresh();
        void RememberRule()
        {
            var rule = new RenameRule(pre.Text, post.Text, find.Text, replace.Text, first.Text, digits.Text,
                KeepOriginal(), index.IsChecked == true, randomStep.IsChecked == true);
            string previewName = rule.Prefix + (rule.Keep ? "〔原名〕" : "") + rule.Suffix +
                (rule.Numbered ? rule.Start.PadLeft(int.Parse(rule.Digits), '0') : "");
            if (rule.Keep && rule.Find != "") previewName += $"   ·   {rule.Find} → {rule.Replace}";
            if (rule.Numbered && rule.RandomStep) previewName += "   ·   随机跳数";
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
                removeName.IsChecked = !rule.Keep; index.IsChecked = rule.Numbered;
                randomStep.IsChecked = rule.RandomStep;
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
                ApplyRename(files, dst);
                files = dst;
                Refresh();
                RememberRule();
                Note($"已重命名 {count} 个文件");
            }
            catch (Exception e) { Note(e.Message); }
        }, "Primary"));
    }
}
