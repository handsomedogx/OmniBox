using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

partial class Box
{
    // Run with --quality-check <directory>. The window uses its own new data directory.
    async Task CheckQuality(string output)
    {
        var report = Path.Combine(output, "quality-check.txt");
        async Task Test(string name, Func<Task> check)
        {
            try
            {
                await check();
                File.AppendAllText(report, $"PASS {name}\n");
            }
            catch (Exception ex)
            {
                Environment.ExitCode = 1;
                File.AppendAllText(report, $"FAIL {name}: {ex}\n");
            }
        }
        File.WriteAllText(report, "");
        await Test("历史记录并发、清空、写入失败、恢复", () => Task.Run(() => CheckHistoryQuality(store)));
        await Test("PDF 快照、批量 GIF 时长、文件名大小写", () => CheckMediaQuality(store));
        await Test("编辑器草稿、未提交节点、退出确认、复制换行", () => CheckEditorQuality(store));
        await Test("无进度超时", async () =>
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await Engine.RunTracked(async () =>
                {
                    await Task.Delay(Timeout.Infinite, Engine.StopToken);
                    return "";
                }, _ => { }, deadline.Token, TimeSpan.FromMilliseconds(200));
                throw new Exception("未触发超时");
            }
            catch (TimeoutException) { }
        });
        await Test("取消、移除等待项、队列继续、临时文件清理", CheckQueueQuality);
        await Test("取消已启动的 FFmpeg 子进程", Engine.CheckMediaCancellation);
        File.AppendAllText(report, "DONE\n");
        Close();
    }

    async Task CheckQueueQuality()
    {
        var dir = Directory.CreateDirectory(Path.Combine(store, "jobs")).FullName;
        var source = Path.Combine(dir, "sample.png");
        var image = new PngBitmapEncoder();
        image.Frames.Add(BitmapFrame.Create(ToolArtwork(3)));
        using (var stream = File.Create(source)) image.Save(stream);
        queue.Enqueue(new Job(9, source, dir, "ico"));
        queue.Enqueue(new Job(4, source, dir, "webp"));
        queue.Enqueue(new Job(3, source, dir, "jpg"));
        Home(5);
        ProcessQueue();
        void Click(string text) => FindControls<Button>(page).First(b => b.Content?.ToString() == text)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click("移除");
        if (queue.Count != 1 || queue.Peek().Tool != 3) throw new Exception("等待项移除错误");
        Click("取消当前任务");
        await queueRun.WaitAsync(TimeSpan.FromSeconds(15));
        if (current != null || queue.Count != 0 || history.Count < 2 ||
            history[1].State != "已取消" || history[0].State != "已完成" || !File.Exists(history[0].Result) ||
            !File.Exists(source) || Directory.GetFiles(dir).Length != 2)
            throw new Exception("取消后输出、临时文件或队列状态异常 " + string.Join(", ", history.Select(h => h.Result)));
    }
}

static partial class Engine
{
    internal static async Task CheckMediaCancellation()
    {
        using var cancel = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = RunTracked(() => Run("ffmpeg", "-nostdin", "-v", "error", "-progress", "pipe:1",
            "-re", "-f", "lavfi", "-i", "color=size=32x32:rate=10", "-t", "20", "-f", "null", "-"),
            p => { if (p.Stage == "媒体处理中") started.TrySetResult(); }, cancel.Token, TimeSpan.FromSeconds(10));
        try { await started.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { await cancel.CancelAsync(); }
        try
        {
            await run.WaitAsync(TimeSpan.FromSeconds(2));
            throw new Exception("运行中的转码未能取消");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
    }
}
