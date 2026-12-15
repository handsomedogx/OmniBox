using System.Text.Json;
using J = System.Text.Json.JsonElement;

internal sealed class CodexUsage
{
    internal readonly record struct Tokens(long Input, long Cached, long Output)
    {
        public long Total => Input + Output;
        public static Tokens operator +(Tokens a, Tokens b) =>
            new(a.Input + b.Input, a.Cached + b.Cached, a.Output + b.Output);
        public static Tokens operator -(Tokens a, Tokens b) =>
            new(a.Input - b.Input, a.Cached - b.Cached, a.Output - b.Output);
    }

    internal record Entry(DateTime Time, string Provider, string Model, Tokens Usage);
    internal readonly List<Entry> Entries = [];
    internal int Files, Failed, Errors, Replays, Empty;

    internal static string DefaultFolder()
    {
        var home = Environment.GetEnvironmentVariable("CODEX_HOME");
        return string.IsNullOrWhiteSpace(home)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex")
            : home;
    }

    internal static CodexUsage Scan(string root, CancellationToken cancel)
    {
        if (!Directory.Exists(root)) throw new IOException("无法访问目录，请选择 Codex 数据目录或 sessions 文件夹。");
        var result = new CodexUsage();
        var folders = new[] { "sessions", "archived_sessions" }
            .Select(name => Path.Combine(root, name)).Where(Directory.Exists).ToArray();
        var options = new EnumerationOptions { RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        var seen = new HashSet<(string, DateTimeOffset, Tokens)>();
        foreach (var folder in folders.Length > 0 ? folders : new[] { root })
        {
            // With an arbitrary directory only inspect top-level logs.
            options.RecurseSubdirectories = folders.Length > 0 ||
                new DirectoryInfo(root).Name.Equals("sessions", StringComparison.OrdinalIgnoreCase);
            foreach (var file in Directory.EnumerateFiles(folder, "*.jsonl", options))
            {
                cancel.ThrowIfCancellationRequested();
                result.Files++;
                var before = result.Entries.Count;
                try { result.Read(file, seen, cancel); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { result.Failed++; continue; }
                if (before == result.Entries.Count) result.Empty++;
            }
        }
        return result;
    }

    static J Get(J obj, string field) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(field, out var value) ? value : default;
    static string? Str(J obj, string field) => Get(obj, field) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    static Tokens? Counts(J data)
    {
        if (data.ValueKind != JsonValueKind.Object) return null;
        long Count(string name) => Get(data, name) is { ValueKind: JsonValueKind.Number } v &&
            v.TryGetInt64(out var n) && n >= 0 ? n : throw new JsonException();
        long input = Count("input_tokens");
        long cached = Get(data, "cached_input_tokens").ValueKind == JsonValueKind.Undefined ? 0 : Count("cached_input_tokens");
        return new(input, Math.Min(input, cached), Count("output_tokens"));
    }

    void Read(string path, HashSet<(string, DateTimeOffset, Tokens)> seen, CancellationToken cancel)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, bufferSize: 65536);
        string provider = "未知来源", model = "未知模型";
        Tokens previous = default;
        while (reader.ReadLine() is { } line)
        {
            cancel.ThrowIfCancellationRequested();
            // Avoid deserializing message bodies and large tool results.
            if (!line.Contains("\"token_count\"") && !line.Contains("\"turn_context\"") &&
                !line.Contains("\"session_meta\"")) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                var p = Get(root, "payload");
                switch (Str(root, "type"))
                {
                    case "session_meta":
                        provider = Str(p, "model_provider") ?? provider;
                        model = Str(p, "model") ?? model;
                        continue;
                    case "turn_context":
                        model = Str(p, "model") ?? model;
                        continue;
                    case "event_msg" when Str(p, "type") == "token_count": break;
                    default: continue;
                }
                var info = Get(p, "info");
                if (info.ValueKind == JsonValueKind.Null) continue;
                var stamp = Get(root, "timestamp");
                if (stamp.ValueKind != JsonValueKind.String || !stamp.TryGetDateTimeOffset(out var time)) throw new JsonException();
                var total = Counts(Get(info, "total_token_usage"));
                var last = Counts(Get(info, "last_token_usage"));
                if (total == null && last == null) throw new JsonException();
                if (total == previous && previous.Total > 0) { Replays++; continue; }
                // Some rollouts only store cumulative usage. Compute the delta before date filtering.
                var usage = last ?? (total!.Value.Total < previous.Total ? total.Value : total.Value - previous);
                previous = total ?? previous + usage;
                if (usage.Total == 0) continue;
                if (usage.Input < 0 || usage.Output < 0 || usage.Cached < 0 || usage.Cached > usage.Input) throw new JsonException();
                // Forked threads may contain an identical copy of earlier events.
                if (!seen.Add((provider, time, previous))) { Replays++; continue; }
                Entries.Add(new(time.LocalDateTime, provider, Str(info, "model") ?? model, usage));
            }
            catch (JsonException) { Errors++; }
        }
    }
}
