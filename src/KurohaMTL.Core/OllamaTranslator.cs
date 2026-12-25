using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace KurohaMTL;

/// <summary>Translates with a model running on this PC through Ollama: free, no key, works offline.</summary>
public sealed class OllamaTranslator(AppConfig cfg) : Translator(cfg)
{
    // Long timeout: the first request also loads the model into memory.
    private static readonly HttpClient Http = new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromMinutes(3) };

    protected override async Task<string?> CompleteAsync(string prompt, byte[]? png, CancellationToken ct)
    {
        try
        {
            using var response = await Http.PostAsJsonAsync(Cfg.OllamaUrl.TrimEnd('/') + "/api/chat", new
            {
                model = Cfg.OllamaModel,
                stream = false,
                keep_alive = "30m",
                format = Schema,
                options = new { temperature = 0.2 },
                messages = new object[]
                {
                    new { role = "system", content = SystemPrompt },
                    new { role = "user", content = prompt },
                },
            }, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new TranslationException($"Model not downloaded yet. Run: ollama pull {Cfg.OllamaModel}");
            if (!response.IsSuccessStatusCode)
                throw new TranslationException($"Ollama error {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(ct)}");
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return body.GetProperty("message").GetProperty("content").GetString();
        }
        catch (HttpRequestException e)
        {
            throw new TranslationException("Can't reach Ollama. Install it from ollama.com and make sure it is running.", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException("Ollama took too long. Try a smaller ollama_model.", e);
        }
    }
}
