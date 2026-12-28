using System.Text.Json;
using System.Text.Json.Serialization;

namespace KurohaMTL;

/// <summary>Settings, read from config.json next to the program. Every field is optional.</summary>
public sealed class AppConfig
{
    // --- Translation -----------------------------------------------------
    /// <summary>"GoogleTranslateV2": free, no key. "GoogleTranslateLegitimate": official Google Cloud API, needs a key.</summary>
    public string Translator { get; set; } = KurohaMTL.Translator.Free;
    /// <summary>Google Cloud API key, only for the official API. If empty, GOOGLE_TRANSLATE_API_KEY is used.</summary>
    public string GoogleApiKey { get; set; } = "";
    /// <summary>Language name ("Japanese") or code ("ja").</summary>
    public string SourceLanguage { get; set; } = "Japanese";
    public string TargetLanguage { get; set; } = "English";
    /// <summary>Fixed renderings, e.g. "勇者": "Hero".</summary>
    public Dictionary<string, string> Glossary { get; set; } = new();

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

    /// <summary>Writes the commented default settings if there is no file yet. Never touches an existing one.</summary>
    public static void CreateIfMissing(string path)
    {
        if (File.Exists(path))
            return;
        using var defaults = typeof(AppConfig).Assembly.GetManifestResourceStream("config.example.json")!;
        using var file = new FileStream(path, FileMode.CreateNew);
        defaults.CopyTo(file);
    }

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
        if (!new[] { KurohaMTL.Translator.Free, KurohaMTL.Translator.Official }.Contains(Translator, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException($"translator must be \"{KurohaMTL.Translator.Free}\" or \"{KurohaMTL.Translator.Official}\"");
        foreach (string language in new[] { SourceLanguage, TargetLanguage })
            if (LanguageCodes.Find(language) is null)
                throw new InvalidDataException($"unknown language \"{language}\"; use a name such as \"Japanese\" or a code such as \"ja\"");
        if (PollIntervalMs < 50)
            throw new InvalidDataException("poll_interval_ms must be at least 50");
    }
}
