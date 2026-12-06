namespace KeyFix.Core.Settings;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8
}

/// <summary>A global hotkey gesture. Parsing/formatting is independent of WPF.</summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, uint VirtualKey)
{
    private static readonly Dictionary<string, uint> KeyNames = BuildKeyNames();
    private static readonly Dictionary<uint, string> VirtualKeyNames = KeyNames
        .GroupBy(kv => kv.Value)
        .ToDictionary(g => g.Key, g => CanonicalKeyName(g.First().Key));

    public bool IsEmpty => VirtualKey == 0;
    public bool HasModifier => Modifiers != HotkeyModifiers.None;

    public static HotkeyGesture Empty => new(HotkeyModifiers.None, 0);

    public static bool TryParse(string? text, out HotkeyGesture gesture, out string error)
    {
        gesture = Empty;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "میانبر خالی است.";
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            error = "قالب میانبر معتبر نیست.";
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        uint key = 0;
        foreach (var raw in parts)
        {
            var part = raw.Trim();
            if (TryParseModifier(part, out var modifier))
            {
                modifiers |= modifier;
                continue;
            }

            if (key != 0)
            {
                error = "میانبر فقط می‌تواند یک کلید اصلی داشته باشد.";
                return false;
            }

            if (!TryParseKey(part, out key))
            {
                error = $"کلید «{part}» شناخته نشد.";
                return false;
            }
        }

        if (key == 0)
        {
            error = "میانبر باید یک کلید اصلی داشته باشد.";
            return false;
        }

        if (modifiers == HotkeyModifiers.None)
        {
            error = "میانبر باید حداقل یکی از کلیدهای Ctrl، Alt، Shift یا Win را داشته باشد.";
            return false;
        }

        if (IsReserved(modifiers, key))
        {
            error = "این ترکیب توسط ویندوز رزرو شده است.";
            return false;
        }

        gesture = new HotkeyGesture(modifiers, key);
        return true;
    }

    public static HotkeyGesture Parse(string text)
    {
        if (!TryParse(text, out var gesture, out var error))
            throw new FormatException(error);
        return gesture;
    }

    public static bool TryParseModifier(string text, out HotkeyModifiers modifier)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "ctrl":
            case "control":
                modifier = HotkeyModifiers.Control;
                return true;
            case "alt":
            case "menu":
                modifier = HotkeyModifiers.Alt;
                return true;
            case "shift":
                modifier = HotkeyModifiers.Shift;
                return true;
            case "win":
            case "windows":
            case "meta":
                modifier = HotkeyModifiers.Win;
                return true;
            default:
                modifier = HotkeyModifiers.None;
                return false;
        }
    }

    public static bool TryParseKey(string text, out uint virtualKey)
    {
        virtualKey = 0;
        var key = text.Trim();
        if (key.Length == 1)
        {
            char c = char.ToUpperInvariant(key[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                virtualKey = c;
                return true;
            }
        }

        if (key.StartsWith('F') && int.TryParse(key[1..], out int f) && f is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + f - 1);
            return true;
        }

        string normalized = key.ToLowerInvariant().Replace(" ", string.Empty);
        foreach (var (name, vk) in KeyNames)
        {
            if (string.Equals(name.Replace(" ", string.Empty), normalized, StringComparison.OrdinalIgnoreCase))
            {
                virtualKey = vk;
                return true;
            }
        }

        return false;
    }

    public override string ToString() =>
        IsEmpty ? string.Empty : $"{FormatModifiers(Modifiers)}+{GetKeyName(VirtualKey)}";

    public string ToDisplayString() => ToString();

    public static string GetKeyName(uint virtualKey)
    {
        if (VirtualKeyNames.TryGetValue(virtualKey, out var name)) return name;
        if (virtualKey is >= 0x41 and <= 0x5A) return ((char)virtualKey).ToString();
        if (virtualKey is >= 0x30 and <= 0x39) return ((char)virtualKey).ToString();
        if (virtualKey is >= 0x70 and <= 0x87) return $"F{virtualKey - 0x70 + 1}";
        return $"0x{virtualKey:X2}";
    }

    public static string FormatModifiers(HotkeyModifiers modifiers)
    {
        var parts = new List<string>(4);
        if (modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        return string.Join("+", parts);
    }

    private static bool IsReserved(HotkeyModifiers modifiers, uint key)
    {
        // Ctrl+Alt+Delete is owned by the OS; Win+L etc. are not useful as global hotkeys.
        if (modifiers == (HotkeyModifiers.Control | HotkeyModifiers.Alt) && key == 0x2E) return true;
        if (modifiers == HotkeyModifiers.Win && key is 0x4C or 0x44) return true;
        if (modifiers == HotkeyModifiers.Alt && key == 0x09) return true;
        if (modifiers == HotkeyModifiers.Alt && key == 0x73) return true;
        return false;
    }

    private static Dictionary<string, uint> BuildKeyNames()
    {
        var names = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        for (char c = 'A'; c <= 'Z'; c++) names[c.ToString()] = c;
        for (char c = '0'; c <= '9'; c++) names[c.ToString()] = c;

        names["Space"] = 0x20;
        names["Spacebar"] = 0x20;
        names["Enter"] = 0x0D;
        names["Return"] = 0x0D;
        names["Tab"] = 0x09;
        names["Escape"] = 0x1B;
        names["Esc"] = 0x1B;
        names["Backspace"] = 0x08;
        names["Delete"] = 0x2E;
        names["Del"] = 0x2E;
        names["Insert"] = 0x2D;
        names["Ins"] = 0x2D;
        names["Home"] = 0x24;
        names["End"] = 0x23;
        names["PageUp"] = 0x21;
        names["PageDown"] = 0x22;
        names["Left"] = 0x25;
        names["Up"] = 0x26;
        names["Right"] = 0x27;
        names["Down"] = 0x28;
        names["Comma"] = 0xBC;
        names["OemComma"] = 0xBC;
        names["Period"] = 0xBE;
        names["OemPeriod"] = 0xBE;
        names["Slash"] = 0xBF;
        names["OemQuestion"] = 0xBF;
        names["Semicolon"] = 0xBA;
        names["OemSemicolon"] = 0xBA;
        names["Quote"] = 0xDE;
        names["OemQuotes"] = 0xDE;
        names["OpenBracket"] = 0xDB;
        names["OemOpenBrackets"] = 0xDB;
        names["CloseBracket"] = 0xDD;
        names["OemCloseBrackets"] = 0xDD;
        names["Backslash"] = 0xDC;
        names["OemPipe"] = 0xDC;
        names["Minus"] = 0xBD;
        names["OemMinus"] = 0xBD;
        names["Plus"] = 0xBB;
        names["OemPlus"] = 0xBB;
        names["Tilde"] = 0xC0;
        names["OemTilde"] = 0xC0;
        names["PrintScreen"] = 0x2C;
        names["Pause"] = 0x13;
        names["CapsLock"] = 0x14;
        names["NumLock"] = 0x90;
        names["ScrollLock"] = 0x91;

        for (int i = 1; i <= 24; i++) names[$"F{i}"] = (uint)(0x70 + i - 1);
        return names;
    }

    private static string CanonicalKeyName(string raw) => raw switch
    {
        "Spacebar" => "Space",
        "Return" => "Enter",
        "Esc" => "Escape",
        "Del" => "Delete",
        "Ins" => "Insert",
        _ => raw
    };
}
