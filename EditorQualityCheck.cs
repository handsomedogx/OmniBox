using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;

partial class Box
{
    async Task CheckEditorQuality(string dir)
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        static void Tap(DependencyObject root, string caption) =>
            FindControls<Button>(root).First(b => b.Content?.ToString() == caption)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var file = Path.Combine(dir, $"draft-{Guid.NewGuid():N}.json");
        var previousSave = chooseJsonSaveFile;
        var previousConfirm = confirmDiscard;
        int saveCount = 0;
        try
        {
            chooseJsonSaveFile = () => { saveCount++; return file; };
            confirmDiscard = _ => false;
            Tool(15, null);
            var editor = FindControls<TextEditor>(page).Single();
            editor.Document.Replace(0, editor.Document.TextLength, "{\"x\":1}");
            await Task.Delay(350);
            var tree = FindControls<TreeView>(page).Single();
            var root = (TreeViewItem)tree.Items[0];
            Tap((StackPanel)root.Header, "＋");
            var draft = (TreeViewItem)root.Items[root.Items.Count - 1];
            var fields = FindControls<TextBox>((StackPanel)draft.Header).ToArray();
            fields[0].Text = "x";
            fields[1].Text = "42";
            Tap(page, "保存");
            var font = FindControls<ComboBox>(page).Single(c => c.Items.Contains("16px"));
            font.SelectedItem = "16px";
            Check(saveCount == 0 && font.SelectedItem?.ToString() == "14px" && editor.IsReadOnly &&
                  fields[1].Text == "42" && !File.Exists(file), "无效的 JSON 节点不应保存或被重建丢弃");

            fields[0].Text = "y";
            Tap(page, "保存");
            Check(saveCount == 1 && JsonNode.Parse(File.ReadAllText(file))!["y"]!.GetValue<int>() == 42 &&
                  !editor.IsReadOnly && CanCloseEditors(), "保存未提交的 JSON 节点失败");
            editor.Undo();
            Check(!CanCloseEditors(), "撤销保存内容后缺少退出保护");
            editor.Redo();
            Check(CanCloseEditors(), "重做恢复保存状态后仍被标记为未保存");
            editor.Document.Insert(0, " ");
            jsonImport!(file);
            Check(editor.Text.StartsWith(' '), "取消打开文件仍覆盖了 JSON 草稿");

            Tool(21, null);
            var diff = FindControls<TextEditor>(page).First();
            diff.Document.Insert(0, "对比草稿");
            Navigate(false);
            Home(1);
            for (int i = 0; i < 14; i++) Home(i % 2 == 0 ? 7 : 1);
            Check(!CanCloseEditors(), "导航淘汰后退出未提示");
            Tool(21, null);
            Check(FindControls<TextEditor>(page).First() == diff && diff.Text == "对比草稿" && diff.CanUndo,
                "导航分支丢失对比内容或撤销记录");
            Tool(15, null);
            Check(FindControls<TextEditor>(page).Single() == editor && editor.Text.StartsWith(' ') && editor.CanUndo,
                "导航历史淘汰丢失 JSON 内容或撤销记录");
            editor.Undo();
            Check(!CanCloseEditors(), "遗漏非当前页的文本对比草稿");
            diff.Undo();
            Check(CanCloseEditors(), "撤销至原始内容后仍有退出提示");
            foreach (var end in new[] { "\n", "\r\n", "\n\n" })
            {
                Check(Report("a", "a" + end, Compare("a", "a" + end)) == "+ " + end, "新增换行丢失");
                Check(Report("a" + end, "a", Compare("a" + end, "a")) == "− " + end, "删除换行丢失");
            }
        }
        finally
        {
            chooseJsonSaveFile = previousSave;
            confirmDiscard = previousConfirm;
            File.Delete(file);
        }
    }
}
