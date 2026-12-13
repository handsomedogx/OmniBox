class Smoke
{
    public static async Task Test(string dir)
    {
        var root = Directory.CreateTempSubdirectory("OmniBox-test-").FullName;
        foreach (var sub in new[] { "A", "B" })
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, sub)).FullName;
            var source = Path.Combine(folder, "test.png");
            File.Copy(Path.Combine(dir, "test.png"), source);
            var job = new Job(3, source, "", "jpg");
            var first = await Engine.Execute(job);
            var second = await Engine.Execute(job);
            if (first != Path.Combine(folder, "test_OmniBox.jpg") || second != Path.Combine(folder, "test_OmniBox_2.jpg") || !File.Exists(first))
                throw new Exception("源目录或重名导出测试失败");
            File.Delete(first);
            File.Delete(second);
            File.Delete(source);
            Directory.Delete(folder);
        }
        Directory.Delete(root);
        foreach (var (id, src, ext) in new[] { (0, "mp4", "mp4"), (1, "mp4", "wav"), (2, "mp4", "mp3"), (3, "png", "jpg"), (4, "png", "webp"), (5, "docx", "pdf"), (6, "wav", "srt") })
        {
            if (id == 6 && !File.Exists(dir + "/ggml-base.bin")) continue; try
            {
                var result = await Engine.Execute(new(id, Path.Combine(dir, "test." + src), dir, ext, 1, 2, id == 0, 80, "en", dir + "/ggml-base.bin"));
                File.AppendAllText(dir + "/test.log", result + "\n");
            }
            catch (Exception e) { File.AppendAllText(dir + "/test.log", e + "\n"); }
        }
    }
}


