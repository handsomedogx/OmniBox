record TaskProgress(string Stage, double? Fraction = null, string Detail = "");
static partial class Engine
{
    static readonly AsyncLocal<Action<TaskProgress>?> progress = new();
    internal static void Report(string stage, double? fraction = null, string detail = "") => progress.Value?.Invoke(new(stage, fraction, detail));
    public static async Task<string> ExecuteTracked(Job job, Action<TaskProgress> report)
    {
        progress.Value = report;
        try { Report("准备文件"); return await Execute(job); }
        finally { progress.Value = null; }
    }
}
