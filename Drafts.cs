using System.Windows;
using System.Windows.Threading;

partial class Box
{
    // At most one live workspace per editor. Retain the controls, including undo,
    // when navigation truncates its history or the user takes a different branch.
    readonly Dictionary<int, Visit> editorVisits = new();
    readonly Dictionary<int, Func<bool>> editorChanges = new();

    void RememberEditor(Visit visit)
    {
        if (visit.View != null && editorChanges.ContainsKey(visit.Id))
            editorVisits[visit.Id] = visit;
    }

    bool ResumeEditor()
    {
        if (!editorVisits.TryGetValue(screen, out var visit)) return false;
        Attach(screen, visit);
        int version = navigationVersion;
        Dispatcher.InvokeAsync(() =>
        {
            if (version == navigationVersion) scroll.ScrollToVerticalOffset(visit.Offset);
        }, DispatcherPriority.Loaded);
        return true;
    }

    Func<string, bool>? confirmDiscard;
    bool ConfirmDiscard(string question) => confirmDiscard?.Invoke(question) ??
        (IsCheckRun || MessageBox.Show(this, question, "OmniBox", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);

    bool CanCloseEditors()
    {
        var names = editorChanges.Where(pair => pair.Value()).Select(pair => labels[pair.Key - 10]);
        var list = string.Join("、", names);
        return list.Length == 0 || ConfirmDiscard($"「{list}」有未保存的内容。退出会丢失这些内容，仍要退出吗？");
    }
}
