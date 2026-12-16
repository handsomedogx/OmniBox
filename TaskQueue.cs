using System.ComponentModel;
using System.Windows;

partial class Box
{
    CancellationTokenSource? currentStop;
    Task queueRun = Task.CompletedTask;
    bool closingAfterCancel, discardConfirmed;

    static string NameOf(Job j) => labels[j.Tool] + (j.QwenPython != null ? " · Qwen" : "") +
        (j.IconSize > 0 ? $" {j.IconSize}px" : "") + "   ·   " + Path.GetFileName(j.File);

    void CancelCurrent()
    {
        if (currentStop == null || currentStop.IsCancellationRequested) return;
        _ = currentStop.CancelAsync();
        taskProgress = new("正在取消", null, "正在清理临时文件…");
        Update();
    }

    void RemoveWaiting(Job item)
    {
        // Jobs with identical parameters can be scheduled more than once.
        int count = queue.Count;
        bool removed = false;
        for (int i = 0; i < count; i++)
        {
            var next = queue.Dequeue();
            if (!removed && ReferenceEquals(next, item)) removed = true;
            else queue.Enqueue(next);
        }
        Update();
    }

    void ProcessQueue()
    {
        if (queueRun.IsCompleted) queueRun = DrainQueue();
        else Update();
    }

    async Task DrainQueue()
    {
        try
        {
            while (queue.TryDequeue(out var job))
            {
                using var stop = new CancellationTokenSource();
                currentStop = stop;
                current = job;
                taskWatch.Restart();
                taskProgress = new("准备文件");
                Update();
                string name = $"{DateTime.Now:MM-dd HH:mm}   " + NameOf(job);
                string state, result;
                try
                {
                    result = await Engine.ExecuteTracked(job, p => Dispatcher.BeginInvoke(() =>
                    {
                        if (currentStop != stop || stop.IsCancellationRequested) return;
                        taskProgress = p;
                        RefreshTaskProgress();
                    }), stop.Token);
                    state = "已完成";
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    state = "已取消";
                    result = "已取消处理，未导出结果。";
                }
                catch (Exception ex)
                {
                    state = "失败";
                    result = ex.Message;
                }
                RecordHistory(new(name, state, result, taskWatch.Elapsed.TotalSeconds));
            }
        }
        finally
        {
            currentStop = null;
            current = null;
            taskWatch.Stop();
            Update();
        }
    }

    void OnClosingRequested(object? sender, CancelEventArgs e)
    {
        if (closingAfterCancel) { e.Cancel = true; return; }
        if (!discardConfirmed && !CanCloseEditors()) { e.Cancel = true; return; }
        if (!discardConfirmed && (currentStop != null || qwenInstall != null))
        {
            e.Cancel = true;
            if (MessageBox.Show(this, "是否取消正在处理的任务和组件安装、移除等待项并退出？已导出的文件将保留。",
                "退出 OmniBox", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                == MessageBoxResult.Yes) CancelAndExit();
            return;
        }
        if (!CanCloseHistory()) { e.Cancel = true; return; }
        setup?.Cancel();
        Reset();
    }

    async void CancelAndExit()
    {
        closingAfterCancel = true;
        IsEnabled = false;
        queue.Clear();
        CancelCurrent();
        setup?.Cancel();
        if (qwenInstall != null) await qwenInstall.CancelAsync();
        await queueRun;
        // Defer the second Close even if the last job finished in the confirmation dialog.
        await System.Windows.Threading.Dispatcher.Yield();
        IsEnabled = true;
        closingAfterCancel = false;
        discardConfirmed = true;
        try { Close(); }
        finally { discardConfirmed = false; }
    }
}
