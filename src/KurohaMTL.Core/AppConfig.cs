using System.Text.Json;
using System.Text.Json.Serialization;

namespace KurohaMTL;

/// <summary>Settings, read from config.json next to the program. Every field is optional.</summary>
public sealed class AppConfig
{
    // --- Translation -----------------------------------------------------
    /// <summary>"ollama": free, runs on this PC. "claude": Claude API, paid, needs a key.</summary>
    public string Translator { get; set; } = "ollama";
    public string OllamaModel { get; set; } = "gemma3:4b";
    public string OllamaUrl { get; set; } = "http://localhost:11434";
    /// <summary>Claude model, used when translator is "claude".</summary>
    public string Model { get; set; } = "claude-opus-5-6";
    /// <summary>low (fastest) | medium | high | xhigh | max. Opus 5.6 always thinks; effort sets how much.</summary>
    public string Effort { get; set; } = "low";
    public string SourceLanguage { get; set; } = "Japanese";
    public string TargetLanguage { get; set; } = "English";
    /// <summary>Recent lines sent with each request so names and tone stay consistent.</summary>
    public int ContextLines { get; set; } = 6;
    /// <summary>Notes about the game: setting, characters, tone.</summary>
    public string GameNotes { get; set; } = "";
    /// <summary>Fixed renderings, e.g. "勇者": "Hero".</summary>
    public Dictionary<string, string> Glossary { get; set; } = new();

    // --- OCR -------------------------------------------------------------
    /// <summary>
    /// "claude": (only with translator "claude") send the screenshot, Claude reads and translates it in one step.
    /// "windows": Windows' built-in OCR (needs the Japanese language pack), only text is sent.
    /// </summary>
    public string OcrEngine { get; set; } = "windows";

    // --- Auto mode -------------------------------------------------------
    public int PollIntervalMs { get; set; } = 400;
    /// <summary>Percentage of the box's pixels that must change to count as new text.</summary>
    public double ChangeThreshold { get; set; } = 0.5;
    /// <summary>Polls the text must stay still before translating (waits out typewriter text).</summary>
    public int StableFrames { get; set; } = 2;

    // --- Overlay ---------------------------------------------------------
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 18;
    public bool ShowOriginal { get; set; } = true;
    public double OverlayOpacity { get; set; } = 0.85;
    public double OverlayWidth { get; set; } = 720;

    // --- Hotkeys ---------------------------------------------------------
    public string HotkeyChoices { get; set; } = "F7";
    public string HotkeySelectRegion { get; set; } = "F8";
    public string HotkeyTranslate { get; set; } = "F9";
    public string HotkeyToggleAuto { get; set; } = "F10";
    public string HotkeyToggleOverlay { get; set; } = "F11";
    public string HotkeyQuit { get; set; } = "Ctrl+Shift+Q";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static AppConfig Load(string path)
    {
        if (!File.Exists(path))
            return new AppConfig();
        try
        {
            var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), JsonOptions) ?? new AppConfig();
            cfg.Validate();
            return cfg;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)}: {e.Message}", e);
        }
    }

    public void Validate()
    {
        if (Translator is not ("ollama" or "claude"))
            throw new InvalidDataException("translator must be \"ollama\" or \"claude\"");
        if (OcrEngine == "claude" && Translator != "claude")
            throw new InvalidDataException("ocr_engine \"claude\" only works with translator \"claude\"; use \"windows\"");
        if (!Uri.TryCreate(OllamaUrl, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            throw new InvalidDataException("ollama_url must be an address such as http://localhost:11434");
        if (!ClaudeTranslator.EffortLevels.ContainsKey(Effort))
            throw new InvalidDataException($"effort must be one of {string.Join(", ", ClaudeTranslator.EffortLevels.Keys)}");
        if (PollIntervalMs < 50)
            throw new InvalidDataException("poll_interval_ms must be at least 50");
        if (OcrEngine is not ("claude" or "windows"))
            throw new InvalidDataException("ocr_engine must be \"claude\" or \"windows\"");
    }
}
