using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

namespace KurohaMTL;

/// <summary>Translates with the Claude API (paid, needs a key).</summary>
public sealed class ClaudeTranslator(AppConfig cfg, AnthropicClient? client = null) : Translator(cfg)
{
    private const string FallbackBeta = "server-side-fallback-2026-07-01";

    public static readonly IReadOnlyDictionary<string, Effort> EffortLevels = new Dictionary<string, Effort>
    {
        ["low"] = Effort.Low,
        ["medium"] = Effort.Medium,
        ["high"] = Effort.High,
        ["xhigh"] = Effort.Xhigh,
        ["max"] = Effort.Max,
    };

    private readonly AnthropicClient _client = client ?? new AnthropicClient();

    protected override async Task<string?> CompleteAsync(string prompt, byte[]? png, CancellationToken ct)
    {
        var content = new List<BetaContentBlockParam>();
        if (png is not null)
            content.Add(new BetaImageBlockParam
            {
                Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(png), MediaType = MediaType.ImagePng },
            });
        content.Add(new BetaTextBlockParam { Text = prompt });

        BetaMessage response;
        try
        {
            response = await _client.Beta.Messages.Create(new MessageCreateParams
            {
                Model = Cfg.Model,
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
                    Effort = EffortLevels[Cfg.Effort],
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
            throw new TranslationException($"Model \"{Cfg.Model}\" not found.", e);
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
            return null;
        if (stop == "refusal")
            throw new TranslationException("Claude declined to translate this text.");
        if (stop != "end_turn")
            throw new TranslationException($"No usable reply (stop reason: {stop}).");
        foreach (var block in response.Content.Reverse())
            if (block.TryPickText(out BetaTextBlock? text))
                return text.Text;
        return null;
    }
}
