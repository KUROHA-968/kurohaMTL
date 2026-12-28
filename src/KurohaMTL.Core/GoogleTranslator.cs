using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KurohaMTL;

public sealed record Translation(string Speaker, string Source, string Text)
{
    public static readonly Translation Empty = new("", "", "");
    public string Display => Speaker.Length > 0 ? $"{Speaker}: {Text}" : Text;
}

public sealed class TranslationException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Translates with the Google Cloud Translation API v2 ("Basic").</summary>
public sealed class GoogleTranslator
{
    public const string DefaultUrl = "https://translation.googleapis.com/language/translate/v2";
    public const string KeyVariable = "GOOGLE_TRANSLATE_API_KEY";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly string _url, _key, _source, _target;
    private readonly Dictionary<string, string> _glossary;
    private readonly Regex? _terms;
    private readonly Dictionary<string, Translation> _cache = new();

    public GoogleTranslator(AppConfig cfg, string url = DefaultUrl)
    {
        _url = url;
        _key = (string.IsNullOrWhiteSpace(cfg.GoogleApiKey)
            ? Environment.GetEnvironmentVariable(KeyVariable) ?? "" : cfg.GoogleApiKey).Trim();
        _source = LanguageCodes.Find(cfg.SourceLanguage) ?? cfg.SourceLanguage;
        _target = LanguageCodes.Find(cfg.TargetLanguage) ?? cfg.TargetLanguage;
        _glossary = cfg.Glossary.Where(p => p.Key.Length > 0).ToDictionary(p => p.Key, p => p.Value);
        if (_glossary.Count > 0) // longest first, so "生徒会長" wins over "生徒"
            _terms = new Regex(string.Join("|", _glossary.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape)));
    }

    public async Task<Translation> TranslateTextAsync(string text, CancellationToken ct = default)
    {
        var lines = Lines(text);
        if (lines.Count == 0)
            return Translation.Empty;
        string source = string.Join("\n", lines);
        if (_cache.TryGetValue(source, out var cached))
            return cached;

        // A first line followed by an opening quote is a name box, not part of the sentence.
        bool named = lines.Count > 1 && lines[1][0] is ('「' or '『' or '（');
        // The box wraps sentences across lines; Google would translate each line on its own.
        string body = string.Join(Joiner, lines.Skip(named ? 1 : 0));
        var reply = await RequestAsync(named ? [lines[0], body] : [body], ct);
        var result = new Translation(named ? reply[0] : "", source, reply[^1]);
        _cache[source] = result;
        return result;
    }

    /// <summary>Translates a menu of choices, one numbered line each.</summary>
    public async Task<Translation> TranslateChoicesAsync(string text, CancellationToken ct = default)
    {
        var lines = Lines(text);
        if (lines.Count == 0)
            return Translation.Empty;
        var reply = await RequestAsync(lines, ct);
        return new Translation("", string.Join("\n", lines),
            string.Join("\n", reply.Select((t, i) => $"{i + 1}. {t}")));
    }

    private string Joiner => _source.StartsWith("ja") || _source.StartsWith("zh") ? "" : " ";

    private static List<string> Lines(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>HTML input lets glossary terms be marked as "do not translate".</summary>
    private string ToHtml(string line)
    {
        if (_terms is null)
            return WebUtility.HtmlEncode(line);
        var html = new System.Text.StringBuilder();
        int at = 0;
        foreach (Match m in _terms.Matches(line))
        {
            html.Append(WebUtility.HtmlEncode(line[at..m.Index]))
                .Append("<span translate=\"no\">").Append(WebUtility.HtmlEncode(_glossary[m.Value])).Append("</span>");
            at = m.Index + m.Length;
        }
        return html.Append(WebUtility.HtmlEncode(line[at..])).ToString();
    }

    private static string FromHtml(string html) =>
        WebUtility.HtmlDecode(Regex.Replace(html, "</?span[^>]*>", "")).Trim();

    private async Task<List<string>> RequestAsync(List<string> lines, CancellationToken ct)
    {
        if (_key.Length == 0)
            throw new TranslationException($"No Google API key. Right-click here, choose Open settings, fill in google_api_key, then restart.");

        using var request = new HttpRequestMessage(HttpMethod.Post, _url)
        {
            Content = JsonContent.Create(new { q = lines.Select(ToHtml), source = _source, target = _target, format = "html" }),
        };
        // In a header rather than the address, so it can't end up in logs.
        if (!request.Headers.TryAddWithoutValidation("X-Goog-Api-Key", _key))
            throw new TranslationException("The Google API key contains invalid characters.");

        string body;
        HttpStatusCode status;
        try
        {
            using var response = await Http.SendAsync(request, ct);
            status = response.StatusCode;
            body = await response.Content.ReadAsStringAsync(ct);
        }
        catch (HttpRequestException e)
        {
            throw new TranslationException("Can't reach Google Translate. Check your internet connection.", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException("Google Translate took too long to answer.", e);
        }

        if (status != HttpStatusCode.OK)
            throw new TranslationException($"Google Translate error {(int)status}: {ErrorMessage(body)}");
        try
        {
            using var doc = JsonDocument.Parse(body);
            var result = doc.RootElement.GetProperty("data").GetProperty("translations").EnumerateArray()
                .Select(t => FromHtml(t.GetProperty("translatedText").GetString() ?? "")).ToList();
            if (result.Count == lines.Count)
                return result;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { }
        throw new TranslationException("Google Translate sent an unexpected reply.");
    }

    private static string ErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.GetProperty("error").GetProperty("message").GetString() ?? "no details";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return "no details";
        }
    }
}
