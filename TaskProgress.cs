record TaskProgress(string Stage, double? Fraction = null, string Detail = "");

static partial class Engine
{
    // A job may be waiting inside a synchronous library (Word, PDF, model loading).
    // Once cancelled, it must never publish output, even if the library returns later.
    sealed class RunContext(CancellationTokenSource stop, Action<TaskProgress> report, TimeSpan idle)
    {
        internal readonly CancellationToken Token = stop.Token;
        int state; // 0 working, 1 publishing, 2 abandoned
        internal bool Abandon() => Interlocked.CompareExchange(ref state, 2, 0) != 1;
        internal void Publish()
        {
            Token.ThrowIfCancellationRequested();
            if (Interlocked.CompareExchange(ref state, 1, 0) != 0) throw new OperationCanceledException(Token);
        }
        internal void Notify(TaskProgress progress)
        {
            if (Token.IsCancellationRequested) return;
            stop.CancelAfter(idle);
            report(progress);
        }
    }

    static readonly AsyncLocal<RunContext?> active = new();
    internal static CancellationToken StopToken => active.Value?.Token ?? CancellationToken.None;
    internal static void Report(string stage, double? fraction = null, string detail = "") =>
        active.Value?.Notify(new(stage, fraction, detail));

    internal static CancellationTokenRegistration StopProcessOnCancel(Process process, CancellationToken token) =>
        token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        });

    public static Task<string> ExecuteTracked(Job job, Action<TaskProgress> report, CancellationToken cancel = default) =>
        RunTracked(() => Execute(job), report, cancel, TimeSpan.FromMinutes(30));

    internal static async Task<string> RunTracked(Func<Task<string>> execute, Action<TaskProgress> report,
        CancellationToken cancel, TimeSpan idle)
    {
        cancel.ThrowIfCancellationRequested();
        var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var context = new RunContext(stop, report, idle);
        stop.CancelAfter(idle);
        var work = Task.Run(async () =>
        {
            active.Value = context;
            try { Report("准备文件"); return await execute(); }
            finally { active.Value = null; }
        });
        try
        {
            return await work.WaitAsync(context.Token).ConfigureAwait(false);
        }
        catch (Exception) when (context.Token.IsCancellationRequested)
        {
            // A final move already in progress owns the result. Never report it as cancelled.
            if (!context.Abandon()) return await work.ConfigureAwait(false);
            await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(3))).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            throw new TimeoutException("任务长时间没有进度，已停止等待。请检查源文件和本地组件后重试。");
        }
        finally
        {
            // Keep the token alive for any library still unwinding in the background.
            _ = work.ContinueWith(t => { _ = t.Exception; stop.Dispose(); }, CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }
}
