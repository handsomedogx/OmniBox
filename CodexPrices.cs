using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

internal sealed class CodexPrices
{
    const string Source = "https://raw.githubusercontent.com/Wei-Shaw/model-price-repo/main/model_prices_and_context_window";
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 8_000_000 };
    internal enum Mode { Automatic, Standard, Custom }
    internal record Rule(string Provider, string Model, Mode Mode, double[]? Rates)
    {
        public bool Matches(CodexUsage.Entry entry) => Provider == entry.Provider && Model == entry.Model;
    }
    internal record Tier(long Threshold, double Input, double Cache, double Output);
    readonly Dictionary<string, List<Tier>> models = new(StringComparer.OrdinalIgnoreCase);
    public int Count => models.Count;
    string hash = "";

    internal IReadOnlyList<Tier> Tiers(string name)
    {
        if (name.StartsWith("openai/", StringComparison.OrdinalIgnoreCase)) name = name[7..];
        return models.TryGetValue(name, out var tiers) ? tiers : [];
    }

    internal Tier? RateFor(CodexUsage.Entry entry, double[]? fallback, Rule? rule = null)
    {
        var tiers = Tiers(entry.Model);
        if (rule?.Mode == Mode.Custom) fallback = rule.Rates;
        else if (tiers.Count > 0)
            return rule?.Mode == Mode.Standard ? tiers[0] : tiers.Last(r => entry.Usage.Input > r.Threshold);
        return fallback == null ? null : new Tier(-1, fallback[0] / 1e6, fallback[1] / 1e6, fallback[2] / 1e6);
    }

    public double? Estimate(CodexUsage.Entry entry, double[]? fallback, Rule? rule = null)
    {
        var t = entry.Usage;
        var rate = RateFor(entry, fallback, rule);
        return rate == null ? null : (t.Input - t.Cached) * rate.Input + t.Cached * rate.Cache + t.Output * rate.Output;
    }

    internal static CodexPrices Parse(byte[] bytes, string expected)
    {
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("价格文件 SHA256 校验失败");
        var prices = new CodexPrices { hash = expected };
        using var doc = JsonDocument.Parse(bytes);
        foreach (var model in doc.RootElement.EnumerateObject())
        {
            var item = model.Value;
            if (item.ValueKind != JsonValueKind.Object) continue;
            double? Rate(string field) => item.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Number &&
                v.TryGetDouble(out var n) && double.IsFinite(n) && n >= 0 ? n : null;
            if (Rate("input_cost_per_token") is not double input ||
                Rate("output_cost_per_token") is not double output) continue;
            var tiers = new List<Tier> { new(-1, input, Rate("cache_read_input_token_cost") ?? input, output) };
            foreach (var field in item.EnumerateObject())
            {
                var match = Regex.Match(field.Name, @"^input_cost_per_token(_above_(\d{1,6})k_tokens)$");
                if (!match.Success || Rate(field.Name) is not double high) continue;
                var suffix = match.Groups[1].Value;
                tiers.Add(new(long.Parse(match.Groups[2].Value) * 1000, high,
                    Rate("cache_read_input_token_cost" + suffix) ?? Rate("cache_read_input_token_cost") ?? high,
                    Rate("output_cost_per_token" + suffix) ?? output));
            }
            prices.models[model.Name] = tiers.OrderBy(t => t.Threshold).ToList();
        }
        if (prices.Count == 0) throw new InvalidDataException("未找到可用模型价格");
        return prices;
    }

    record Cache(string Hash, byte[] Data);
    const string Filename = "codex-prices.json";
    public static CodexPrices Load(string dir)
    {
        var saved = JsonSerializer.Deserialize<Cache>(File.ReadAllBytes(Path.Combine(dir, Filename))) ?? throw new JsonException();
        return Parse(saved.Data, saved.Hash);
    }

    public async Task<CodexPrices> Update(string dir, CancellationToken token)
    {
        var expected = (await Client.GetStringAsync(Source + ".sha256", token).ConfigureAwait(false)).Trim();
        if (!Regex.IsMatch(expected, "^[a-fA-F0-9]{64}$")) throw new InvalidDataException("校验文件格式错误");
        if (expected.Equals(hash, StringComparison.OrdinalIgnoreCase)) return this;
        var bytes = await Client.GetByteArrayAsync(Source + ".json", token).ConfigureAwait(false);
        var prices = Parse(bytes, expected);
        string path = Path.Combine(dir, Filename);
        string tmp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllBytesAsync(tmp, JsonSerializer.SerializeToUtf8Bytes(new Cache(expected, bytes)), token).ConfigureAwait(false);
            File.Move(tmp, path, true);
        }
        finally { File.Delete(tmp); }
        return prices;
    }
}
