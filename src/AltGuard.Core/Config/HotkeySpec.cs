namespace AltGuard.Core.Config;

/// <summary>Parses hotkey strings like "Ctrl+Shift+F7" into RegisterHotKey modifiers and virtual-key codes.</summary>
public static class HotkeySpec
{
    public const uint ModAlt = 1, ModControl = 2, ModShift = 4, ModWin = 8;

    private static readonly Dictionary<string, int> Keys = BuildTable();

    private static Dictionary<string, int> BuildTable()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i <= 24; i++) d["F" + i] = 0x6F + i;
        for (char c = 'A'; c <= 'Z'; c++) d[c.ToString()] = c;
        for (char c = '0'; c <= '9'; c++) d[c.ToString()] = c;
        for (int i = 0; i <= 9; i++) d["NumPad" + i] = 0x60 + i;
        d["Insert"] = 0x2D;
        d["Delete"] = 0x2E;
        d["Home"] = 0x24;
        d["End"] = 0x23;
        d["PageUp"] = 0x21;
        d["PageDown"] = 0x22;
        d["Pause"] = 0x13;
        d["Space"] = 0x20;
        d["Tab"] = 0x09;
        d["Escape"] = 0x1B;
        d["Up"] = 0x26;
        d["Down"] = 0x28;
        d["Left"] = 0x25;
        d["Right"] = 0x27;
        d["Oemtilde"] = 0xC0;
        d["OemTilde"] = 0xC0;
        d["`"] = 0xC0;
        d["Oemcomma"] = 0xBC;
        d["Oemperiod"] = 0xBE;
        d["OemMinus"] = 0xBD;
        d["Oemplus"] = 0xBB;
        d["OemOpenBrackets"] = 0xDB;
        d["OemCloseBrackets"] = 0xDD;
        d["OemSemicolon"] = 0xBA;
        d["OemQuotes"] = 0xDE;
        d["OemPipe"] = 0xDC;
        d["OemQuestion"] = 0xBF;
        return d;
    }

    public static bool TryParse(string? text, out uint modifiers, out int vkey)
    {
        modifiers = 0;
        vkey = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        bool haveKey = false;
        foreach (var raw in text.Split('+'))
        {
            string part = raw.Trim();
            if (part.Length == 0) return false;
            switch (part.ToLowerInvariant())
            {
                case "ctrl":
                case "control": modifiers |= ModControl; continue;
                case "alt": modifiers |= ModAlt; continue;
                case "shift": modifiers |= ModShift; continue;
                case "win":
                case "windows": modifiers |= ModWin; continue;
            }
            if (haveKey) return false;
            if (!Keys.TryGetValue(part, out int vk)) return false;
            vkey = vk;
            haveKey = true;
        }
        if (!haveKey)
        {
            modifiers = 0;
            return false;
        }
        return true;
    }
}
