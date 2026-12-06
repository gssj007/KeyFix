using KeyFix.Core.Models;
using KeyFix.Core.Text;

namespace KeyFix.Core.Keyboard;

/// <summary>
/// Converts text by physical key position between one Persian and one English layout.
/// </summary>
public sealed class LayoutPair
{
    private static readonly Dictionary<char, char> FaToEnPunctuation = new()
    {
        ['،'] = ',',
        ['؛'] = ';',
        ['؟'] = '?',
        ['٬'] = ',',
        ['٫'] = '.',
        ['«'] = '"',
        ['»'] = '"',
        ['٪'] = '%',
    };

    private static readonly Dictionary<char, char> EnToFaPunctuation = new()
    {
        [','] = '،',
        [';'] = '؛',
        ['?'] = '؟',
    };

    private readonly Dictionary<char, char> _faToEn;
    private readonly Dictionary<char, char> _enToFa;

    public LayoutPair(KeyboardLayout persian, KeyboardLayout english)
    {
        Persian = persian ?? throw new ArgumentNullException(nameof(persian));
        English = english ?? throw new ArgumentNullException(nameof(english));

        _faToEn = BuildLetterMap(persian, english);
        _enToFa = BuildLetterMap(english, persian);

        // Arabic look-alike forms are common in pasted text; map them like their Persian counterparts.
        AddAlias(_faToEn, '\u064A', '\u06CC'); // ي -> ی
        AddAlias(_faToEn, '\u0643', '\u06A9'); // ك -> ک
        AddAlias(_faToEn, '\u0649', '\u06CC'); // ى -> ی
        AddAlias(_faToEn, '\u06C0', '\u06AF'); // ۀ -> گ fallback only if missing
    }

    public KeyboardLayout Persian { get; }
    public KeyboardLayout English { get; }

    public string PersianDisplayName => Persian.DisplayName;
    public string EnglishDisplayName => English.DisplayName;

    public string Convert(string? text, LayoutDirection direction)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return direction switch
        {
            LayoutDirection.PersianToEnglish => ConvertPersianToEnglish(text),
            LayoutDirection.EnglishToPersian => ConvertEnglishToPersian(text),
            _ => text
        };
    }

    public string ConvertPersianToEnglish(string text)
    {
        var result = new char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r' || c == '\n' || c == '\t' || c == '\u200C' || c == '\u200D' || c == '\uFEFF')
            {
                result[i] = c;
                continue;
            }

            if (PersianText.IsPersianDigit(c) || PersianText.IsArabicIndicDigit(c))
            {
                result[i] = PersianText.ToLatinDigit(c);
                continue;
            }

            if (FaToEnPunctuation.TryGetValue(c, out var punctuation))
            {
                result[i] = punctuation;
                continue;
            }

            if (!PersianText.IsPersianLetter(c))
            {
                result[i] = c;
                continue;
            }

            char normalized = PersianText.NormalizeLayoutChar(c);
            if (_faToEn.TryGetValue(normalized, out var mapped))
                result[i] = mapped;
            else
                result[i] = c;
        }

        return new string(result);
    }

    public string ConvertEnglishToPersian(string text)
    {
        var result = new char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r' || c == '\n' || c == '\t' || c == '\u200C' || c == '\u200D' || c == '\uFEFF')
            {
                result[i] = c;
                continue;
            }

            if (PersianText.IsLatinLetter(c) && _enToFa.TryGetValue(c, out var mapped))
            {
                result[i] = mapped;
                continue;
            }

            bool followedByLetter = i + 1 < text.Length && PersianText.IsLatinLetter(text[i + 1]);
            bool precededByLetter = i > 0 && PersianText.IsLatinLetter(text[i - 1]);

            // These keys produce Persian letters in the Windows layout. They are rare as prose
            // punctuation, and converting them is essential for words such as چطوری or پسوند.
            switch (c)
            {
                case '[': result[i] = 'ج'; continue;
                case ']': result[i] = 'چ'; continue;
                case '\\': result[i] = 'پ'; continue;
            }

            // Punctuation keys are ambiguous. A semicolon/apostrophe next to a word is almost always
            // the Persian letter ک/گ typed on an English layout, so convert it physically. A comma
            // at a word end is more likely a real comma (English prose); only convert it when it
            // continues a word (e.g. "sghl," remains سلام، but "sghl,vd" becomes سلامورد).
            if (c is ',' or ';' or '\'')
            {
                bool asLetter = c == ','
                    ? followedByLetter
                    : (followedByLetter || precededByLetter);

                if (asLetter)
                {
                    result[i] = c switch
                    {
                        ',' => 'و',
                        ';' => 'ک',
                        _ => 'گ'
                    };
                    continue;
                }

                if (EnToFaPunctuation.TryGetValue(c, out mapped))
                {
                    result[i] = mapped;
                    continue;
                }

                result[i] = c;
                continue;
            }

            if (EnToFaPunctuation.TryGetValue(c, out mapped))
            {
                result[i] = mapped;
                continue;
            }

            result[i] = c;
        }

        return new string(result);
    }

    /// <summary>Maps one token with the same rules as full text conversion.</summary>
    public string ConvertToken(string token, LayoutDirection direction)
    {
        if (string.IsNullOrWhiteSpace(token)) return token ?? string.Empty;
        bool hasLeading = char.IsWhiteSpace(token[0]);
        bool hasTrailing = char.IsWhiteSpace(token[^1]);
        var core = Convert(token.Trim(), direction);
        return (hasLeading ? " " : string.Empty) + core + (hasTrailing ? " " : string.Empty);
    }

    private static Dictionary<char, char> BuildLetterMap(KeyboardLayout from, KeyboardLayout to)
    {
        var map = new Dictionary<char, char>(160);
        // Only the unshifted and shifted positions are authoritative for text conversion.
        // Caps-lock variants would otherwise map "H" to the unshifted Persian letter instead of "آ".
        foreach (var slot in from.Slots)
        {
            if (slot.Shift is KeyShiftState.Caps or KeyShiftState.ShiftCaps) continue;
            if (!char.IsLetter(slot.Character)) continue;
            var target = to.GetCharacter(slot.ScanCode, slot.Shift);
            if (target is null || target.Value == ' ' || char.IsControl(target.Value)) continue;
            map.TryAdd(slot.Character, target.Value);
        }

        return map;
    }

    private static void AddAlias(Dictionary<char, char> map, char alias, char canonical)
    {
        if (!map.ContainsKey(alias) && map.TryGetValue(canonical, out var mapped))
            map[alias] = mapped;
    }
}

public sealed record DirectionDetection(
    LayoutDirection Direction,
    double Confidence,
    string Reason,
    TextScriptInfo Script)
{
    public bool CanConvert => Direction is LayoutDirection.PersianToEnglish or LayoutDirection.EnglishToPersian;
}

public static class DirectionDetector
{
    /// <summary>
    /// Detects the intended conversion from the script of the text. Mixed-script text is deliberately
    /// left alone; explicit Force shortcuts can still convert it.
    /// </summary>
    public static DirectionDetection Detect(string? text)
    {
        var info = PersianText.Analyze(text);
        if (info.TotalLetters == 0)
        {
            return new DirectionDetection(LayoutDirection.Auto, 0, "متنی برای تشخیص پیدا نشد.", info);
        }

        if (info.IsMixed)
        {
            return new DirectionDetection(
                LayoutDirection.Auto,
                0,
                "متن ترکیبی فارسی و انگلیسی است؛ برای جلوگیری از خرابی، تبدیل خودکار انجام نمی‌شود.",
                info);
        }

        if (info.PersianLetters > 0)
        {
            double confidence = info.PersianLetters >= 2 ? 0.99 : 0.9;
            return new DirectionDetection(
                LayoutDirection.PersianToEnglish,
                confidence,
                "متن فارسی است؛ تبدیل به چیدمان انگلیسی.",
                info);
        }

        return new DirectionDetection(
            LayoutDirection.EnglishToPersian,
            info.LatinLetters >= 2 ? 0.99 : 0.9,
            "متن انگلیسی است؛ تبدیل به چیدمان فارسی.",
            info);
    }

    public static LayoutDirection Resolve(string? text, LayoutDirection requested)
    {
        if (requested != LayoutDirection.Auto) return requested;
        return Detect(text).Direction;
    }
}

public sealed record ConversionOutcome(
    LayoutDirection Direction,
    string Converted,
    bool Changed,
    double Confidence,
    string Message)
{
    public static ConversionOutcome None(string message) =>
        new(LayoutDirection.Auto, string.Empty, false, 0, message);
}

/// <summary>High-level entry point used by the UI and tests.</summary>
public sealed class LayoutConversionService
{
    private readonly WindowsLayoutProvider _provider;

    public LayoutConversionService(WindowsLayoutProvider? provider = null)
    {
        _provider = provider ?? WindowsLayoutProvider.Create();
        Pair = CreatePair();
    }

    public LayoutPair Pair { get; private set; }
    public IReadOnlyList<KeyboardLayout> InstalledLayouts => _provider.Installed;
    public KeyboardLayout Persian => Pair.Persian;
    public KeyboardLayout English => Pair.English;

    public void Reload(string? persianLayoutId = null, string? englishLayoutId = null)
    {
        var pair = _provider.GetConversionPair(persianLayoutId, englishLayoutId);
        Pair = new LayoutPair(pair.Persian, pair.English);
    }

    public ConversionOutcome Convert(string? text, LayoutDirection direction)
    {
        if (string.IsNullOrEmpty(text))
            return ConversionOutcome.None("متنی وارد نشده است.");

        var detection = direction == LayoutDirection.Auto
            ? DirectionDetector.Detect(text)
            : new DirectionDetection(direction, 1, "تبدیل اجباری.", PersianText.Analyze(text));

        if (direction == LayoutDirection.Auto && !detection.CanConvert)
            return ConversionOutcome.None(detection.Reason);

        var converted = Pair.Convert(text, detection.Direction);
        bool changed = !string.Equals(converted, text, StringComparison.Ordinal);
        return new ConversionOutcome(
            detection.Direction,
            converted,
            changed,
            detection.Confidence,
            changed ? "تبدیل انجام شد." : "متنی برای تبدیل پیدا نشد.");
    }

    private LayoutPair CreatePair()
    {
        var pair = _provider.GetConversionPair();
        return new LayoutPair(pair.Persian, pair.English);
    }
}
