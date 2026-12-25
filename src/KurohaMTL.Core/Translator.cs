using System.Text;
using System.Text.Json;

namespace KurohaMTL;

public sealed record Translation(string Speaker, string Source, string Text)
{
    public static readonly Translation Empty = new("", "", "");
    public string Display => Speaker.Length > 0 ? $"{Speaker}: {Text}" : Text;
}

public sealed class TranslationException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Shared prompt, context and caching. Subclasses send the request to one service.</summary>
public abstract class Translator
{
    protected static readonly Dictionary<string, JsonElement> Schema = new()
    {
        ["type"] = JsonSerializer.SerializeToElement("object"),
        ["properties"] = JsonSerializer.SerializeToElement(new
        {
            speaker = new { type = "string" },
            source = new { type = "string" },
            translation = new { type = "string" },
        }),
        ["required"] = JsonSerializer.SerializeToElement(new[] { "speaker", "source", "translation" }),
        ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
    };

    protected readonly AppConfig Cfg;
    private readonly Queue<Translation> _history = new();
    private readonly Dictionary<string, Translation> _cache = new();

    public static Translator Create(AppConfig cfg) =>
        cfg.Translator == "claude" ? new ClaudeTranslator(cfg) : new OllamaTranslator(cfg);

    protected Translator(AppConfig cfg)
    {
        Cfg = cfg;
        SystemPrompt = BuildSystemPrompt(cfg);
    }

    public string SystemPrompt { get; }

    public static string BuildSystemPrompt(AppConfig cfg)
    {
        string src = cfg.SourceLanguage, tgt = cfg.TargetLanguage;
        var sb = new StringBuilder();
        sb.AppendLine($"You translate {src} video game text into natural, fluent {tgt} for a player reading along in real time.");
        sb.AppendLine();
        sb.AppendLine("Guidelines:");
        sb.AppendLine("- Translate the meaning and tone, not word for word. Keep it about as concise as the original so it reads well in a small overlay.");
        sb.AppendLine("- Keep each character's voice consistent with the earlier lines you are shown.");
        sb.AppendLine("- Keep honorifics (-san, -chan, senpai) and romanise names with Hepburn unless the glossary says otherwise.");
        sb.AppendLine("- The text may come from OCR and contain misread characters. Infer the intended text from context, and put your corrected reading in `source`.");
        sb.AppendLine("- If a speaker name is shown (a name box, or 【Name】 styling), put the translated name in `speaker` and only the spoken line in `translation`. Otherwise leave `speaker` empty.");
        sb.AppendLine("- Ignore UI chrome such as buttons, menus or Auto/Skip/Log labels unless that is the only text.");
        sb.AppendLine("- If there is no readable text, return empty strings.");
        if (!string.IsNullOrWhiteSpace(cfg.GameNotes))
        {
            sb.AppendLine().AppendLine("About this game:").AppendLine(cfg.GameNotes.Trim());
        }
        if (cfg.Glossary.Count > 0)
        {
            sb.AppendLine().AppendLine("Glossary (always use these renderings):");
            foreach (var (k, v) in cfg.Glossary.OrderBy(p => p.Key, StringComparer.Ordinal))
                sb.AppendLine($"- {k} = {v}");
        }
        return sb.ToString().TrimEnd();
    }

    public async Task<Translation> TranslateTextAsync(string text, CancellationToken ct = default)
    {
        text = text.Trim();
        if (text.Length == 0)
            return Translation.Empty;
        if (_cache.TryGetValue(text, out var cached))
            return cached;
        var result = await RequestAsync(ContextBlock() + $"Translate this {Cfg.SourceLanguage} game text (from OCR):\n\n{text}", null, ct);
        _cache[text] = result;
        return result;
    }

    public Task<Translation> TranslateImageAsync(byte[] png, CancellationToken ct = default) =>
        RequestAsync(ContextBlock() + $"This is a screenshot of a game's text box. Read the {Cfg.SourceLanguage} text in it and translate it.", png, ct);

    /// <summary>Returns the reply's JSON, or null if the service could not match the schema.</summary>
    protected abstract Task<string?> CompleteAsync(string prompt, byte[]? png, CancellationToken ct);

    private string ContextBlock()
    {
        if (_history.Count == 0)
            return "";
        var sb = new StringBuilder("Earlier lines, for context only (do not translate them again):\n");
        foreach (var t in _history)
            sb.Append(t.Source).Append("\n  -> ").AppendLine(t.Display);
        return sb.AppendLine().ToString();
    }

    private async Task<Translation> RequestAsync(string prompt, byte[]? png, CancellationToken ct)
    {
        for (int attempt = 0; attempt < 2; attempt++) // one retry if the reply misses the schema
        {
            if (await CompleteAsync(prompt, png, ct) is not { } json)
                continue;
            Translation result;
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                result = new Translation(
                    root.GetProperty("speaker").GetString() ?? "",
                    root.GetProperty("source").GetString() ?? "",
                    root.GetProperty("translation").GetString() ?? "");
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                continue;
            }

            if (result.Text.Length > 0)
            {
                _history.Enqueue(result);
                while (_history.Count > Math.Max(0, Cfg.ContextLines))
                    _history.Dequeue();
            }
            return result;
        }
        throw new TranslationException("Translation failed: the reply was not in the expected format.");
    }
}
