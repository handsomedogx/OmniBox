using System.Text.Json;

partial class Box
{
    static void CheckHistoryQuality(string dir)
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        var folder = Directory.CreateDirectory(Path.Combine(dir, "history-" + Guid.NewGuid().ToString("N"))).FullName;
        var path = Path.Combine(folder, "tasks.json");
        var backup = path + ".bak";
        var one = new HistoryStore(folder);
        var two = new HistoryStore(folder);
        List<Entry> a = [], b = [];
        static Entry Done(string name) => new(name, "已完成", name + ".png", 0.25);
        static string[] Names(string file) => JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(file))!
            .Select(e => e.Name).ToArray();

        one.Append(a, Done("首次"));
        Check(Names(backup).SequenceEqual(["首次"]), "首次保存缺少备份");
        File.Delete(path);
        one.Sync(a);
        Check(Names(path).SequenceEqual(["首次"]), "缺少主文件时未能恢复");

        // Two windows opened against the same legacy array, then committed in turn.
        File.WriteAllText(path, """[{"Name":"旧","State":"已完成","Result":"旧.png"}]""");
        one.Sync(a);
        two.Sync(b);
        one.Append(a, Done("甲"));
        two.Append(b, Done("乙"));
        Check(Names(path).SequenceEqual(["乙", "甲", "旧"]), "多窗口记录互相覆盖");
        Check(Names(backup).SequenceEqual(["甲", "旧"]), "没有保留上个有效版本");
        one.Sync(a, clear: true);
        Check(a.Count == 0 && Names(path).Length == 0 && Names(backup).Length == 0, "清空历史没有同步清理备份");
        two.Append(b, Done("新"));
        Check(Names(path).SequenceEqual(["新"]), "旧窗口重新写回清空的记录");

        using (File.Open(path + ".lock", FileMode.Open, FileAccess.Write, FileShare.None))
        {
            two.Append(b, Done("待保存"));
            Check(two.Error != null && two.NeedsSave && b.Count == 2 && Names(path).SequenceEqual(["新"]),
                "互斥失败后没有保留本次操作");
            two.Sync(b, clear: true);
            Check(two.NeedsSave && b.Count == 2 && Names(path).SequenceEqual(["新"]), "清空失败导致记录丢失");
        }
        one.Append(a, Done("其他窗口"));
        two.Sync(b);
        two.Sync(b);
        Check(two.Error == null && !two.NeedsSave && Names(path).SequenceEqual(["待保存", "其他窗口", "新"]),
            "重试保存遗漏或重复了记录");

        // Failure at the replacement step must leave the old file readable.
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            one.Append(a, Done("文件占用"));
        Check(one.NeedsSave && a[0].Name == "文件占用" && Names(path)[0] == "待保存", "替换失败时未保留原记录");
        Check(!Directory.EnumerateFiles(folder, "*.tmp").Any(), "未清理任务记录临时文件");
        one.Sync(a);
        Check(!one.NeedsSave && Names(path)[0] == "文件占用", "文件释放后未恢复保存");

        File.WriteAllText(path, "[null]");
        one.Sync(a);
        Check(one.Recovery != null && Names(path).SequenceEqual(Names(backup)) &&
              File.ReadAllText(Directory.EnumerateFiles(folder, "*.damaged").Single()) == "[null]",
              "损坏历史未恢复或未保留原文件");
        File.WriteAllText(path, "[");
        File.WriteAllText(backup, "null");
        two.Append(b, Done("保留"));
        Check(two.Error != null && two.NeedsSave && File.ReadAllText(path) == "[" &&
              File.ReadAllText(backup) == "null", "损坏的主副本被静默覆盖");
        File.WriteAllText(path, JsonSerializer.Serialize(Enumerable.Range(0, 150).Select(i => Done(i.ToString()))));
        two.Sync(b);
        Check(b.Count == 150 && b[0].Name == "保留" && Names(path).Length == 150, "未按上限合并待保存记录");
    }
}
