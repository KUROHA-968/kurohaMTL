using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

namespace KurohaMTL;

public sealed record Translation(string Speaker, string Source, string Text)
{
    public static readonly Translation Empty = new("", "", "");
    public string Display => Speaker.Length > 0 ? $"{Speaker}: {Text}" : Text;
}

public sealed class TranslationException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Translates game text with Claude, keeping recent lines as context.</summary>
public sealed class Translator
{
    public const string FallbackBeta = "server-side-fallback-2026-07-01";

    public static readonly IReadOnlyDictionary<string, Effort> EffortLevels = new Dictionary<string, Effort>
    {
        ["low"] = Anthropic.Models.Beta.Messages.Effort.Low,
        ["medium"] = Anthropic.Models.Beta.Messages.Effort.Medium,
        ["high"] = Anthropic.Models.Beta.Messages.Effort.High,
        ["xhigh"] = Anthropic.Models.Beta.Messages.Effort.Xhigh,
        ["max"] = Anthropic.Models.Beta.Messages.Effort.Max,
    };

    private static readonly Dictionary<string, JsonElement> Schema = new()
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

    private readonly AppConfig _cfg;
    private readonly AnthropicClient _client;
    private readonly Queue<Translation> _history = new();
    private readonly Dictionary<string, Translation> _cache = new();

    public Translator(AppConfig cfg, AnthropicClient? client = null)
    {
        _cfg = cfg;
        _client = client ?? new AnthropicClient();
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
        var result = await RequestAsync(new List<BetaContentBlockParam>
        {
            new BetaTextBlockParam { Text = ContextBlock() + $"Translate this {_cfg.SourceLanguage} game text (from OCR):\n\n{text}" },
        }, ct);
        _cache[text] = result;
        return result;
    }

    public Task<Translation> TranslateImageAsync(byte[] png, CancellationToken ct = default) =>
        RequestAsync(new List<BetaContentBlockParam>
        {
            new BetaImageBlockParam
            {
                Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(png), MediaType = MediaType.ImagePng },
            },
            new BetaTextBlockParam
            {
                Text = ContextBlock() + $"This is a screenshot of a game's text box. Read the {_cfg.SourceLanguage} text in it and translate it.",
            },
        }, ct);

    private string ContextBlock()
    {
        if (_history.Count == 0)
            return "";
        var sb = new StringBuilder("Earlier lines, for context only (do not translate them again):\n");
        foreach (var t in _history)
            sb.Append(t.Source).Append("\n  -> ").AppendLine(t.Display);
        return sb.AppendLine().ToString();
    }

    private async Task<Translation> RequestAsync(List<BetaContentBlockParam> content, CancellationToken ct)
    {
        string lastProblem = "";
        for (int attempt = 0; attempt < 2; attempt++) // one retry if the reply misses the schema
        {
            BetaMessage response;
            try
            {
                response = await _client.Beta.Messages.Create(new MessageCreateParams
                {
                    Model = _cfg.Model,
                    MaxTokens = 4000,
                    Betas = [FallbackBeta],
                    Fallbacks = new Default(),
                    System = new List<BetaTextBlockParam>
                    {
                        new() { Text = SystemPrompt, CacheControl = new BetaCacheControlEphemeral() },
                    },
                    Messages = [new BetaUserMessageParam { Content = content }],
                    OutputConfig = new BetaOutputConfig
                    {
                        Effort = EffortLevels[_cfg.Effort],
                        Format = new BetaJsonOutputFormat { Schema = Schema },
                    },
                }, ct);
            }
            catch (AnthropicUnauthorizedException e)
            {
                throw new TranslationException("Not signed in to the Claude API: run `ant auth login` or set ANTHROPIC_API_KEY.", e);
            }
            catch (AnthropicNotFoundException e)
            {
                throw new TranslationException($"Model \"{_cfg.Model}\" not found.", e);
            }
            catch (AnthropicRateLimitException e)
            {
                throw new TranslationException("Rate limited by the Claude API; try again shortly.", e);
            }
            catch (AnthropicApiException e)
            {
                throw new TranslationException($"Claude API error {(int)e.StatusCode}: {e.Message}", e);
            }
            catch (AnthropicIOException e)
            {
                throw new TranslationException("Could not reach the Claude API (network error).", e);
            }

            string stop = response.StopReason?.Raw() ?? "";
            if (stop == "schema_enforcement_failed")
            {
                lastProblem = "the reply did not match the expected format";
                continue;
            }
            if (stop == "refusal")
                throw new TranslationException("Claude declined to translate this text.");
            if (stop != "end_turn")
                throw new TranslationException($"No usable reply (stop reason: {stop}).");

            string json = "";
            foreach (var block in response.Content.Reverse())
            {
                if (block.TryPickText(out BetaTextBlock? tb)) { json = tb.Text; break; }
            }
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
                lastProblem = "the reply was not valid JSON";
                continue;
            }

            if (result.Text.Length > 0)
            {
                _history.Enqueue(result);
                while (_history.Count > Math.Max(0, _cfg.ContextLines))
                    _history.Dequeue();
            }
            return result;
        }
        throw new TranslationException($"Translation failed: {lastProblem}.");
    }
}
