using System.Globalization;
using System.Text;
using KeyFix.Core.Models;

namespace KeyFix.Core.Text;

/// <summary>Helpers for Persian/Arabic script and safe text measurement.</summary>
public static class PersianText
{
    private static readonly char[] ArabicLookalikes = { '\u064A', '\u0643', '\u0629', '\u06C0' };
    private static readonly char[] PersianTargets = { '\u06CC', '\u06A9', '\u0647', '\u0647' };

    public static bool IsPersianLetter(char c) =>
        (c >= '\u0621' && c <= '\u063A') ||
        (c >= '\u0641' && c <= '\u064A') ||
        (c >= '\u0671' && c <= '\u06D3') ||
        (c >= '\u06FA' && c <= '\u06FF') ||
        c == '\u200C';

    public static bool IsArabicScriptLetter(char c) =>
        char.GetUnicodeCategory(c) == UnicodeCategory.OtherLetter && IsPersianLetter(c);

    public static bool IsLatinLetter(char c) =>
        (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u024F');

    public static bool IsPersianDigit(char c) => c >= '\u06F0' && c <= '\u06F9';

    public static bool IsArabicIndicDigit(char c) => c >= '\u0660' && c <= '\u0669';

    public static char ToLatinDigit(char c)
    {
        if (IsPersianDigit(c)) return (char)('0' + (c - '\u06F0'));
        if (IsArabicIndicDigit(c)) return (char)('0' + (c - '\u0660'));
        return c;
    }

    public static TextScriptInfo Analyze(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return new TextScriptInfo(0, 0, 0, 0, 0, 0);

        int fa = 0, en = 0, faDigits = 0, latinDigits = 0, whitespace = 0, other = 0;
        foreach (var c in text)
        {
            if (c == '\u200C') continue;
            if (IsPersianLetter(c) && char.IsLetter(c)) fa++;
            else if (IsLatinLetter(c)) en++;
            else if (IsPersianDigit(c) || IsArabicIndicDigit(c)) faDigits++;
            else if (c >= '0' && c <= '9') latinDigits++;
            else if (char.IsWhiteSpace(c)) whitespace++;
            else other++;
        }

        return new TextScriptInfo(fa, en, faDigits, latinDigits, whitespace, other);
    }

    /// <summary>Normalizes Arabic look-alike letters and removes diacritics for dictionary lookup.</summary>
    public static string NormalizeForLookup(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c >= '\u064B' && c <= '\u065F') continue;
            if (c == '\u0670') continue;
            if (c == '\u0640') continue;

            var normalized = c;
            for (int i = 0; i < ArabicLookalikes.Length; i++)
            {
                if (c == ArabicLookalikes[i]) { normalized = PersianTargets[i]; break; }
            }

            if (IsPersianDigit(normalized) || IsArabicIndicDigit(normalized))
                normalized = ToLatinDigit(normalized);

            sb.Append(normalized);
        }

        return sb.ToString().Trim();
    }

    /// <summary>Normalizes Arabic variants but keeps diacritics, for layout conversion.</summary>
    public static char NormalizeLayoutChar(char c) => c switch
    {
        '\u064A' => '\u06CC', // Arabic Yeh -> Persian Yeh
        '\u0643' => '\u06A9', // Arabic Kaf -> Persian Kaf
        _ => c
    };

    public static int CountTextElements(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int count = 0;
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext()) count++;
        return count;
    }

    public static bool HasMixedScripts(string text, int minimumEach = 2)
    {
        var info = Analyze(text);
        return info.PersianLetters >= minimumEach && info.LatinLetters >= minimumEach;
    }

    public static bool ContainsLetters(string text)
    {
        foreach (var c in text)
            if (IsPersianLetter(c) || IsLatinLetter(c)) return true;
        return false;
    }
}

public readonly record struct TextScriptInfo(
    int PersianLetters,
    int LatinLetters,
    int PersianDigits,
    int LatinDigits,
    int Whitespace,
    int Other)
{
    public int TotalLetters => PersianLetters + LatinLetters;
    public bool HasPersian => PersianLetters > 0;
    public bool HasLatin => LatinLetters > 0;
    public bool IsMixed => PersianLetters > 0 && LatinLetters > 0;
    public LanguageKind DominantLanguage =>
        PersianLetters == 0 && LatinLetters == 0 ? LanguageKind.Unknown :
        PersianLetters > LatinLetters ? LanguageKind.Persian :
        LatinLetters > PersianLetters ? LanguageKind.English :
        LanguageKind.Unknown;
}
