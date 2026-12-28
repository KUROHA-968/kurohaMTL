using System.Net;
using System.Text.RegularExpressions;

namespace KurohaMTL;

public sealed record Translation(string Speaker, string Source, string Text)
{
    public static readonly Translation Empty = new("", "", "");
    public string Display => Speaker.Length > 0 ? $"{Speaker}: {Text}" : Text;
}

public sealed class TranslationException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Splits game text into lines, remembers results and applies the glossary. Subclasses call one service.</summary>
public abstract class Translator
{
    /// <summary>Free Google Translate, no key. Same service as XUnity.AutoTranslator's option of this name.</summary>
    public const string Free = "GoogleTranslateV2";
    /// <summary>Google's official Cloud Translation API; needs a key.</summary>
    public const string Official = "GoogleTranslateLegitimate";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    protected readonly string Source, Target;
    private readonly Dictionary<string, string> _glossary;
    private readonly Regex? _terms;
    private readonly Dictionary<string, string> _cache = new();

    public static Translator Create(AppConfig cfg) =>
        cfg.Translator.Equals(Official, StringComparison.OrdinalIgnoreCase) ? new GoogleApiTranslator(cfg) : new GoogleFreeTranslator(cfg);

    protected Translator(AppConfig cfg)
    {
        Source = LanguageCodes.Find(cfg.SourceLanguage) ?? cfg.SourceLanguage;
        Target = LanguageCodes.Find(cfg.TargetLanguage) ?? cfg.TargetLanguage;
        _glossary = cfg.Glossary.Where(p => p.Key.Length > 0).ToDictionary(p => p.Key, p => p.Value);
        if (_glossary.Count > 0) // longest first, so "生徒会長" wins over "生徒"
            _terms = new Regex(string.Join("|", _glossary.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape)));
    }

    public async Task<Translation> TranslateTextAsync(string text, CancellationToken ct = default)
    {
        var lines = Lines(text);
        if (lines.Count == 0)
            return Translation.Empty;

        // A first line followed by an opening quote is a name box, not part of the sentence.
        bool named = lines.Count > 1 && lines[1][0] is ('「' or '『' or '（');
        // The box wraps sentences across lines; Google would translate each line on its own.
        string body = string.Join(Joiner, lines.Skip(named ? 1 : 0));
        var reply = await TranslateLinesAsync(named ? [lines[0], body] : [body], ct);
        return new Translation(named ? reply[0] : "", string.Join("\n", lines), reply[^1]);
    }

    /// <summary>Translates a menu of choices, one numbered line each.</summary>
    public async Task<Translation> TranslateChoicesAsync(string text, CancellationToken ct = default)
    {
        var lines = Lines(text);
        if (lines.Count == 0)
            return Translation.Empty;
        var reply = await TranslateLinesAsync(lines, ct);
        return new Translation("", string.Join("\n", lines),
            string.Join("\n", reply.Select((t, i) => $"{i + 1}. {t}")));
    }

    /// <summary>Returns one translation per line, in order.</summary>
    protected abstract Task<IReadOnlyList<string>> RequestAsync(IReadOnlyList<string> lines, CancellationToken ct);

    /// <summary>Asks the service only for lines it hasn't translated yet, such as a new line by a known speaker.</summary>
    private async Task<List<string>> TranslateLinesAsync(List<string> lines, CancellationToken ct)
    {
        var missing = lines.Where(l => !_cache.ContainsKey(l)).Distinct().ToList();
        if (missing.Count > 0)
        {
            var reply = await RequestAsync(missing, ct);
            for (int i = 0; i < missing.Count; i++)
                _cache[missing[i]] = reply[i];
        }
        return lines.Select(l => _cache[l]).ToList();
    }

    private string Joiner => Source.StartsWith("ja") || Source.StartsWith("zh") ? "" : " ";

    private static List<string> Lines(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>Rewrites a line piece by piece: glossary terms with one function, everything else with the other.</summary>
    protected string ApplyGlossary(string line, Func<string, string> term, Func<string, string> other)
    {
        var result = new System.Text.StringBuilder();
        int at = 0;
        foreach (Match m in _terms?.Matches(line) ?? Enumerable.Empty<Match>())
        {
            result.Append(other(line[at..m.Index])).Append(term(_glossary[m.Value]));
            at = m.Index + m.Length;
        }
        return result.Append(other(line[at..])).ToString();
    }

    protected static async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await Http.SendAsync(request, ct);
            return (response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        }
        catch (HttpRequestException e)
        {
            throw new TranslationException("Can't reach Google Translate. Check your internet connection.", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException("Google Translate took too long to answer.", e);
        }
    }
}
