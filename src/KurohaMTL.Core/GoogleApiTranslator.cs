using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KurohaMTL;

/// <summary>Google's official Cloud Translation API v2 ("Basic"). Needs an API key.</summary>
public sealed class GoogleApiTranslator(AppConfig cfg, string url = GoogleApiTranslator.DefaultUrl) : Translator(cfg)
{
    public const string DefaultUrl = "https://translation.googleapis.com/language/translate/v2";
    public const string KeyVariable = "GOOGLE_TRANSLATE_API_KEY";

    private readonly string _key = (string.IsNullOrWhiteSpace(cfg.GoogleApiKey)
        ? Environment.GetEnvironmentVariable(KeyVariable) ?? "" : cfg.GoogleApiKey).Trim();

    /// <summary>HTML input lets glossary terms be marked as "do not translate".</summary>
    private string ToHtml(string line) =>
        ApplyGlossary(line, t => $"<span translate=\"no\">{WebUtility.HtmlEncode(t)}</span>", WebUtility.HtmlEncode!);

    private static string FromHtml(string html) =>
        WebUtility.HtmlDecode(Regex.Replace(html, "</?span[^>]*>", "")).Trim();

    protected override async Task<IReadOnlyList<string>> RequestAsync(IReadOnlyList<string> lines, CancellationToken ct)
    {
        if (_key.Length == 0)
            throw new TranslationException($"No Google API key. Right-click here, choose Open settings, fill in google_api_key, then restart.");

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new { q = lines.Select(ToHtml), source = Source, target = Target, format = "html" }),
        };
        // In a header rather than the address, so it can't end up in logs.
        if (!request.Headers.TryAddWithoutValidation("X-Goog-Api-Key", _key))
            throw new TranslationException("The Google API key contains invalid characters.");

        var (status, body) = await SendAsync(request, ct);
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
