using System.IO;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace KurohaMTL.App;

/// <summary>Windows' built-in OCR. Needs the language's optional OCR feature installed.</summary>
internal sealed class WindowsOcr
{
    private static readonly Dictionary<string, string> Tags = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Japanese"] = "ja", ["Korean"] = "ko", ["English"] = "en",
        ["Chinese"] = "zh-Hans", ["Simplified Chinese"] = "zh-Hans", ["Traditional Chinese"] = "zh-Hant",
    };

    private readonly OcrEngine _engine;
    private readonly string _separator;

    public WindowsOcr(string language)
    {
        string tag = Tags.GetValueOrDefault(language, language);
        if (!Language.IsWellFormed(tag))
            throw new InvalidOperationException($"Windows OCR doesn't know the language \"{language}\"; use a code such as \"fr\".");
        _engine = OcrEngine.TryCreateFromLanguage(new Language(tag))
            ?? throw new InvalidOperationException($"Windows has no {language} OCR installed. Add {language} in Settings > Time & language > Language.");
        // Windows reports each Japanese or Chinese character as its own "word".
        _separator = tag.StartsWith("ja") || tag.StartsWith("zh") ? "" : " ";
    }

    public async Task<string> ReadAsync(byte[] png)
    {
        using var ms = new MemoryStream(png);
        var decoder = await BitmapDecoder.CreateAsync(ms.AsRandomAccessStream());
        using var bmp = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var result = await _engine.RecognizeAsync(bmp);
        return string.Join("\n", result.Lines.Select(l => string.Join(_separator, l.Words.Select(w => w.Text))));
    }
}
