namespace KurohaMTL;

/// <summary>A global hotkey such as "F9" or "Ctrl+Shift+Q", as Win32 RegisterHotKey values.</summary>
public readonly record struct HotkeyGesture(uint Modifiers, uint VirtualKey)
{
    public const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModWin = 0x8, ModNoRepeat = 0x4000;

    public static HotkeyGesture Parse(string text)
    {
        uint mods = 0;
        uint? key = null;
        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var part = raw.ToUpperInvariant();
            switch (part)
            {
                case "CTRL" or "CONTROL": mods |= ModControl; continue;
                case "SHIFT": mods |= ModShift; continue;
                case "ALT": mods |= ModAlt; continue;
                case "WIN": mods |= ModWin; continue;
            }
            if (key is not null)
                throw new FormatException($"Hotkey \"{text}\" has more than one key");
            key = KeyCode(part) ?? throw new FormatException($"Unknown key \"{raw}\" in hotkey \"{text}\"");
        }
        if (key is null)
            throw new FormatException($"Hotkey \"{text}\" has no key");
        return new HotkeyGesture(mods | ModNoRepeat, key.Value);
    }

    private static uint? KeyCode(string k)
    {
        if (k.Length == 1 && k[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')
            return k[0];
        if (k.Length >= 2 && k[0] == 'F' && int.TryParse(k[1..], out int n) && n is >= 1 and <= 24)
            return (uint)(0x70 + n - 1);
        return k switch
        {
            "SPACE" => 0x20,
            "PAGEUP" => 0x21,
            "PAGEDOWN" => 0x22,
            "END" => 0x23,
            "HOME" => 0x24,
            "INSERT" or "INS" => 0x2D,
            "DELETE" or "DEL" => 0x2E,
            "PAUSE" => 0x13,
            "SCROLLLOCK" => 0x91,
            "`" or "TILDE" => 0xC0,
            _ => null,
        };
    }
}
