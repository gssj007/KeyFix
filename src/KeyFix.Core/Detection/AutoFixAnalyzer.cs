using KeyFix.Core.Dictionaries;
using KeyFix.Core.Keyboard;
using KeyFix.Core.Models;
using KeyFix.Core.Text;

namespace KeyFix.Core.Detection;

public sealed record TokenParts(string Core, string Prefix, string Suffix)
{
    public static TokenParts Split(string token)
    {
        if (string.IsNullOrEmpty(token)) return new TokenParts(string.Empty, string.Empty, string.Empty);
        int start = 0;
        int end = token.Length;
        while (start < end && !PersianText.IsPersianLetter(token[start]) && !PersianText.IsLatinLetter(token[start]) && token[start] != '\u200C')
            start++;
        while (end > start && !PersianText.IsPersianLetter(token[end - 1]) && !PersianText.IsLatinLetter(token[end - 1]) && token[end - 1] != '\u200C')
            end--;
        return new TokenParts(token[start..end], token[..start], token[end..]);
    }
}

public static class TokenGuard
{
    public const int MinimumLength = 3;
    public const int MaximumLength = 32;

    public static bool IsSafeToFix(string core, TextScriptInfo info)
    {
        if (core.Length < MinimumLength || core.Length > MaximumLength) return false;
        if (info.IsMixed) return false;
        if (info.PersianLetters == 0 && info.LatinLetters == 0) return false;

        foreach (var c in core)
        {
            if (char.IsLetter(c) || c == '\u200C' || c == '\'') continue;
            return false;
        }

        // Do not touch tokens with three identical letters in a row (خخخخ, aaaa, ...).
        int run = 1;
        for (int i = 1; i < core.Length; i++)
        {
            if (core[i] == core[i - 1])
            {
                run++;
                if (run >= 3) return false;
            }
            else run = 1;
        }

        // A single repeated character, or obvious keyboard mash.
        var distinct = core.Distinct().Count();
        if (distinct <= 1) return false;
        if (distinct <= 2 && core.Length >= 6) return false;

        return true;
    }

    public static bool LooksLikeUrlOrEmail(string text) =>
        text.Contains("://", StringComparison.Ordinal) ||
        text.Contains('@') ||
        text.Contains("www.", StringComparison.OrdinalIgnoreCase);
}

public sealed record AutoFixSuggestion(
    string OriginalToken,
    string CorrectedToken,
    string OriginalCore,
    string CorrectedCore,
    LayoutDirection Direction,
    double Confidence,
    string Reason)
{
    public bool IsHighConfidence(double threshold) => Confidence >= threshold;
}

/// <summary>
/// Conservative auto-detection. A suggestion is produced only when:
/// the active layout's script matches the typed script, the typed word is not a known word of
/// that language, the converted word IS a known word of the other language, and the token is
/// not code/URL/mixed-script/technical. This is intentionally much stricter than the manual fix.
/// </summary>
public sealed class AutoFixAnalyzer
{
    private readonly LayoutPair _pair;
    private readonly DictionaryStore _dictionaries;

    public AutoFixAnalyzer(LayoutPair pair, DictionaryStore dictionaries)
    {
        _pair = pair;
        _dictionaries = dictionaries;
    }

    public bool IsReady => _dictionaries.IsLoaded;

    public AutoFixSuggestion? Analyze(
        string? token,
        LanguageKind activeLayoutLanguage,
        IEnumerable<string>? ignoredWords = null)
    {
        if (!_dictionaries.IsLoaded || string.IsNullOrWhiteSpace(token)) return null;

        var parts = TokenParts.Split(token.Trim());
        var core = parts.Core;
        var info = PersianText.Analyze(core);
        if (!TokenGuard.IsSafeToFix(core, info)) return null;

        LayoutDirection direction;
        LanguageKind sourceLanguage;
        LanguageKind targetLanguage;
        if (activeLayoutLanguage == LanguageKind.Persian && info.PersianLetters > 0 && info.LatinLetters == 0)
        {
            direction = LayoutDirection.PersianToEnglish;
            sourceLanguage = LanguageKind.Persian;
            targetLanguage = LanguageKind.English;
        }
        else if (activeLayoutLanguage == LanguageKind.English && info.LatinLetters > 0 && info.PersianLetters == 0)
        {
            direction = LayoutDirection.EnglishToPersian;
            sourceLanguage = LanguageKind.Persian;
            targetLanguage = LanguageKind.English;
            direction = LayoutDirection.EnglishToPersian;
            sourceLanguage = LanguageKind.English;
            targetLanguage = LanguageKind.Persian;
        }
        else
        {
            return null;
        }

        var sourceDict = sourceLanguage == LanguageKind.Persian ? _dictionaries.Persian : _dictionaries.English;
        var targetDict = targetLanguage == LanguageKind.Persian ? _dictionaries.Persian : _dictionaries.English;

        if (sourceDict.IsTechnical(core)) return null;
        if (targetDict.IsTechnical(core)) return null;

        if (ignoredWords is not null)
        {
            var normalized = LanguageDictionary.Normalize(core);
            foreach (var ignored in ignoredWords)
            {
                if (string.Equals(LanguageDictionary.Normalize(ignored), normalized, StringComparison.Ordinal))
                    return null;
            }
        }

        var correctedCore = _pair.Convert(core, direction);
        if (string.Equals(correctedCore, core, StringComparison.Ordinal)) return null;

        var correctedInfo = PersianText.Analyze(correctedCore);
        if (targetLanguage == LanguageKind.Persian && correctedInfo.PersianLetters < 2) return null;
        if (targetLanguage == LanguageKind.English && correctedInfo.LatinLetters < 2) return null;

        double sourceScore = sourceDict.Score(core);
        double targetScore = targetDict.Score(correctedCore);
        bool sourceKnown = sourceScore >= 0.55;
        bool targetKnown = targetScore >= 0.55;

        // If the typed text is already a plausible word, or the fixed text is not a word, stay out.
        if (sourceKnown || !targetKnown) return null;

        double confidence = 0.78 + 0.16 * targetScore;
        if (core.Length >= 5) confidence += 0.03;
        if (sourceScore < 0.2) confidence += 0.02;
        if (core.Length == 3) confidence -= 0.02;
        confidence = Math.Clamp(confidence, 0.5, 0.97);

        return new AutoFixSuggestion(
            token.Trim(),
            _pair.Convert(token.Trim(), direction),
            core,
            correctedCore,
            direction,
            confidence,
            direction == LayoutDirection.PersianToEnglish
                ? "به نظر می‌رسد این واژه با چیدمان فارسی تایپ شده و منظور انگلیسی بوده است."
                : "به نظر می‌رسد این واژه با چیدمان انگلیسی تایپ شده و منظور فارسی بوده است.");
    }
}
