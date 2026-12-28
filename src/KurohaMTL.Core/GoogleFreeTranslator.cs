using System.Diagnostics;
using System.Net;
using System.Text.Json;

namespace KurohaMTL;

/// <summary>
/// The service behind the Google Translate website. Free and without a key, but unofficial:
/// Google can change it, or block a PC that sends too much.
/// </summary>
public sealed class GoogleFreeTranslator(AppConfig cfg, string url = GoogleFreeTranslator.DefaultUrl) : Translator(cfg)
{
    public const string DefaultUrl = "https://translate.google.com/_/TranslateWebserverUi/data/batchexecute?rpcids=MkEWBc";

    private static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(500); // between requests
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(1); // after Google says "too many"

    private long _lastRequest, _blockedAt;

    protected override async Task<IReadOnlyList<string>> RequestAsync(IReadOnlyList<string> lines, CancellationToken ct)
    {
        var result = new List<string>();
        foreach (string line in lines)
            result.Add(await TranslateLineAsync(ApplyGlossary(line, t => t, t => t), ct));
        return result;
    }

    private async Task<string> TranslateLineAsync(string line, CancellationToken ct)
    {
        if (_blockedAt != 0 && Pause - Stopwatch.GetElapsedTime(_blockedAt) is { Ticks: > 0 } left)
            throw Blocked(left);
        if (_lastRequest != 0 && Gap - Stopwatch.GetElapsedTime(_lastRequest) is { Ticks: > 0 } wait)
            await Task.Delay(wait, ct);

        string inner = JsonSerializer.Serialize(new object[] { new object[] { line, Source, Target, 1 }, Array.Empty<object>() });
        string outer = JsonSerializer.Serialize(new[] { new[] { new[] { "MkEWBc", inner, null, "generic" } } });
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent([new("f.req", outer)]),
        };
        request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

        HttpStatusCode status;
        string body;
        try { (status, body) = await SendAsync(request, ct); }
        finally { _lastRequest = Stopwatch.GetTimestamp(); }

        if (status == HttpStatusCode.TooManyRequests)
        {
            _blockedAt = Stopwatch.GetTimestamp();
            throw Blocked(Pause);
        }
        if (status != HttpStatusCode.OK)
            throw new TranslationException($"Google Translate error {(int)status}. Try again later.");
        return Parse(body) ?? throw new TranslationException(
            "Google Translate sent an unexpected reply. The free service may have changed.");
    }

    private static TranslationException Blocked(TimeSpan left) =>
        new($"Google is limiting free translations. Wait {Math.Ceiling(left.TotalSeconds)}s, then try again.");

    /// <summary>The reply is a guard line, then JSON whose third field is itself JSON, with one entry per sentence.</summary>
    private static string? Parse(string body)
    {
        try
        {
            using var outer = JsonDocument.Parse(body[body.IndexOf('[')..]);
            using var inner = JsonDocument.Parse(outer.RootElement[0][2].GetString() ?? "null");
            var translation = inner.RootElement[1][0][0];
            if (translation.GetArrayLength() <= 5 || translation[5].ValueKind != JsonValueKind.Array)
                return translation[0].GetString()?.Trim(); // e.g. a single word with several forms
            var sentences = translation[5].EnumerateArray().Select(s => s[0].GetString()?.Trim());
            string joined = string.Join(translation[3].ValueKind == JsonValueKind.True ? " " : "", sentences);
            return joined.Length > 0 ? joined : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
