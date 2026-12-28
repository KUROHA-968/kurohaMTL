using System.Globalization;
using System.Text.RegularExpressions;

namespace KurohaMTL;

/// <summary>Turns a language name such as "Japanese" into the code Google Translate expects.</summary>
public static class LanguageCodes
{
    private static readonly Dictionary<string, string> Special = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Chinese"] = "zh-CN", ["Simplified Chinese"] = "zh-CN", ["Traditional Chinese"] = "zh-TW",
    };

    /// <summary>Accepts an English language name or a code; returns null if it is neither.</summary>
    public static string? Find(string language)
    {
        language = language.Trim();
        if (Special.TryGetValue(language, out var code))
            return code;
        var culture = CultureInfo.GetCultures(CultureTypes.NeutralCultures)
            .FirstOrDefault(c => c.Name.Length > 0 && c.EnglishName.Equals(language, StringComparison.OrdinalIgnoreCase));
        if (culture is not null)
            return culture.Name;
        return Regex.IsMatch(language, "^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$") ? language : null;
    }
}
