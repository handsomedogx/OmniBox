using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

partial class Box
{
    // Each window owns its pending operations, never a snapshot to write back.
    // Keep the lock on a separate file so replacing tasks.json cannot release it.
    sealed class HistoryStore(string directory)
    {
        const int Limit = 150;
        readonly string path = Path.Combine(directory, "tasks.json");
        readonly List<Entry> pending = [];
        public bool NeedsSave => pending.Count != 0;
        public string? Error { get; private set; }
        public string? Recovery { get; set; }
        public string? Notice => Error ?? Recovery;

        static List<Entry>? Read(string file)
        {
            string json;
            try { json = File.ReadAllText(file); }
            catch (FileNotFoundException) { return null; }
            var entries = JsonSerializer.Deserialize<List<Entry>>(json);
            if (entries == null || entries.Any(e => e?.Name == null || e.State == null || e.Result == null ||
                e.Seconds is double s && (!double.IsFinite(s) || s < 0 || s >= TimeSpan.MaxValue.TotalSeconds)))
                throw new JsonException("任务记录格式不完整。");
            return entries.Take(Limit).ToList();
        }

        static void Write(string file, List<Entry> entries, string? previous = null)
        {
            var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, entries);
                    stream.Flush(true);
                }
                if (previous != null) File.Replace(temp, file, previous);
                else File.Move(temp, file, true);
            }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }

        List<Entry> ReadLatest()
        {
            bool damaged = false;
            try
            {
                if (Read(path) is { } records) return records;
            }
            catch (JsonException) { damaged = true; }

            // Only malformed or missing data qualifies for recovery. If a file
            // is merely busy or inaccessible, leave both copies untouched.
            var backup = Read(path + ".bak");
            if (backup == null && !damaged) return [];
            if (backup == null) throw new JsonException("任务记录已损坏，未找到备份。请先检查数据目录中的 tasks.json。");
            var original = damaged ? path + "." + Guid.NewGuid().ToString("N") + ".damaged" : null;
            Write(path, backup, original);
            Recovery = "已从备份恢复任务记录，最近的部分记录可能缺失。" +
                (damaged ? "损坏的原文件已保留在数据目录。" : "");
            return backup;
        }

        public void Append(List<Entry> visible, Entry entry)
        {
            pending.Insert(0, entry);
            visible.Insert(0, entry);
            if (pending.Count > Limit) pending.RemoveAt(Limit);
            if (visible.Count > Limit) visible.RemoveRange(Limit, visible.Count - Limit);
            Sync(visible);
        }

        public void Sync(List<Entry> visible, bool clear = false)
        {
            try
            {
                using var guard = File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                List<Entry> latest;
                if (clear)
                {
                    // Do not resurrect cleared rows if a later load has to use the backup.
                    Write(path + ".bak", []);
                    Write(path, []);
                    latest = [];
                    Recovery = null;
                }
                else
                {
                    latest = ReadLatest();
                    if (NeedsSave)
                    {
                        latest = pending.Concat(latest).Take(Limit).ToList();
                        if (File.Exists(path)) Write(path, latest, path + ".bak");
                        else
                        {
                            Write(path, latest);
                            // The first commit has no previous version. A failed
                            // backup must not replay an already committed append.
                            try { Write(path + ".bak", latest); }
                            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                            {
                                Recovery = "已保存任务记录，但未能创建首次备份。" + e.Message;
                            }
                        }
                    }
                }
                visible.Clear();
                visible.AddRange(latest);
                pending.Clear();
                Error = null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                var action = clear ? "未能清空历史。" : NeedsSave ? "任务记录尚未保存，仅保留在当前窗口。" : "无法读取任务记录。";
                Error = action + " " + e.Message;
            }
        }
    }

    readonly HistoryStore historyStore = new(store);
    Button? historyStatus;

    void InstallHistoryStatus(DockPanel foot)
    {
        historyStatus = B("记录提醒", () => Home(5), "Transparent");
        historyStatus.FontSize = 12;
        historyStatus.Foreground = C(Palette.Amber);
        historyStatus.Padding = new(8, 2, 8, 2);
        DockPanel.SetDock(historyStatus, Dock.Left);
        foot.Children.Add(historyStatus);
        UpdateHistoryStatus();
    }

    void UpdateHistoryStatus()
    {
        if (historyStatus == null) return;
        historyStatus.Content = historyStore.NeedsSave ? "记录未保存" : "记录提醒";
        historyStatus.Visibility = historyStore.Notice == null ? Visibility.Collapsed : Visibility.Visible;
        historyStatus.ToolTip = historyStore.Notice;
    }

    void LoadHistory()
    {
        historyStore.Sync(history);
        UpdateHistoryStatus();
    }

    void RecordHistory(Entry entry)
    {
        historyStore.Append(history, entry);
        UpdateHistoryStatus();
    }

    void ClearHistory()
    {
        if (MessageBox.Show(this, "清空所有窗口已保存的任务记录及当前窗口未保存的记录？导出文件将保留。",
            "清空历史", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        historyStore.Sync(history, clear: true);
        UpdateHistoryStatus();
        Home(5);
    }

    void ShowHistoryNotice()
    {
        if (historyStore.Notice is not string message) return;
        var text = T(message, 13, Palette.Amber);
        text.TextWrapping = TextWrapping.Wrap;
        Add(text);
        var action = historyStore.Error == null ? "知道了" : historyStore.NeedsSave ? "重试保存" : "重新读取";
        Add(Row(B(action, () =>
        {
            if (historyStore.Error == null) historyStore.Recovery = null;
            else historyStore.Sync(history);
            UpdateHistoryStatus();
            Home(5);
        }), B("打开数据目录", () => Open(store))), 6);
    }

    bool CanCloseHistory()
    {
        if (!historyStore.NeedsSave) return true;
        LoadHistory();
        return !historyStore.NeedsSave || MessageBox.Show(this,
            historyStore.Error + "\n\n退出后未保存的记录会丢失，已导出文件不受影响。仍要退出吗？",
            "记录未保存", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}
