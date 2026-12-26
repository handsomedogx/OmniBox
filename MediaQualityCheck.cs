partial class Box
{
    public static async Task CheckMediaQuality(string dir)
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        var first = Path.GetFullPath(Path.Combine(dir, "one", "first.png"));
        var second = Path.GetFullPath(Path.Combine(dir, "two", "second.png"));
        string[] sources = [first, second];
        var submitted = ImagePdfJob(sources, "");
        Array.Reverse(sources);
        Check(submitted.File == first && submitted.Dir == Path.GetDirectoryName(first) &&
              submitted.Pages is [var a, var b] && a == first && b == second, "PDF 任务受提交后的排序影响");
        Check(ImagePdfJob(sources, dir).Pages!.SequenceEqual(sources), "下一次 PDF 任务未使用新顺序");

        // The first clip ends at 3 seconds. 0 means the end of each individual file.
        static Job Gif(string file, double end) => new(11, file, "", "gif", Start: 1, End: end);
        static Task<(double, bool)> Duration(string file) => file switch
        {
            "long" => Task.FromResult((3600d, false)),
            "limit" => Task.FromResult((31d, false)),
            _ => throw new IOException("无法读取时长")
        };
        var lengths = await GifLengths([Gif("first", 0), Gif("limit", 0), Gif("long", 0)], 3, Duration);
        Check(lengths == (1, 3599, 0), "批量 GIF 未针对实际时长提醒");
        Check(await GifLengths([Gif("first", 31), Gif("long", 31)], 50, Duration) == (0, 0, 0),
            "30 秒选区不应触发长 GIF 提醒");
        Check(await GifLengths([Gif("first", 40), Gif("limit", 40), Gif("unknown", 40)], 50, Duration) == (1, 39, 1),
            "GIF 选区未按文件时长截断或漏报未知时长");

        var root = Directory.CreateDirectory(Path.Combine(dir, "rename-" + Guid.NewGuid().ToString("N"))).FullName;
        string[] files = [Path.Combine(root, "photo.jpg")];
        await File.WriteAllTextAsync(files[0], "sample");
        var renamed = RenamePlan(files, "", "", "photo", "Photo", 1, 3, false);
        ApplyRename(files, renamed);
        Check(Path.GetFileName(Directory.EnumerateFiles(root).Single()) == "Photo.jpg" &&
              await File.ReadAllTextAsync(renamed[0]) == "sample", "仅大小写重命名失败");
        await File.WriteAllTextAsync(Path.Combine(root, "other.jpg"), "other");
        try
        {
            RenamePlan(renamed, "", "", "Photo", "other", 1, 3, false);
            throw new InvalidOperationException("未阻止重命名目标冲突");
        }
        catch (IOException) { }

        string[] batch = [renamed[0], Path.Combine(root, "other.jpg")];
        string[] Plan(int start) => RenamePlan(batch, "照片_", "", "", "", start, 3, true, keepOriginal: false, randomSeed: 42);
        try
        {
            Plan(int.MaxValue);
            throw new InvalidOperationException("随机编号超出范围时未阻止重命名");
        }
        catch (IOException) { }
        var preview = Plan(8);
        var confirmed = Plan(8);
        Check(preview.SequenceEqual(confirmed) && Path.GetFileName(preview[0]) == "照片_008.jpg" &&
              int.Parse(Path.GetFileNameWithoutExtension(preview[1]).Split('_')[1]) is >= 9 and <= 17,
              "随机编号预览与确认不一致或超出范围");
        ApplyRename(batch, confirmed);
        Check(await File.ReadAllTextAsync(preview[0]) == "sample" && await File.ReadAllTextAsync(preview[1]) == "other",
              "随机编号重命名结果与预览不一致");
    }
}
