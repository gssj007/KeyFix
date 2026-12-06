using System.Globalization;
using KeyFix.Core.Models;
using KeyFix.Core.Text;

namespace KeyFix.Core.Dictionaries;

/// <summary>
/// Frequency-scored local word lists. The shipped lists are compact (20k entries each) and can be
/// extended by the user's own ignore-list. No text ever leaves the machine.
/// </summary>
public sealed class LanguageDictionary
{
    private readonly Dictionary<string, double> _scores;
    private readonly HashSet<string> _techTerms;

    public LanguageDictionary(LanguageKind language, IEnumerable<KeyValuePair<string, long>> words)
    {
        Language = language;
        _scores = new Dictionary<string, double>(StringComparer.Ordinal);
        _techTerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long max = words.Select(w => w.Value).DefaultIfEmpty(1).Max();
        double maxLog = Math.Log10(max + 1);

        foreach (var (word, count) in words)
        {
            var normalized = Normalize(word);
            if (normalized.Length < 2) continue;
            double score = 0.5 + 0.5 * (Math.Log10(count + 1) / maxLog);
            _scores.TryAdd(normalized, score);

            if (normalized.Contains('\u200C'))
                _scores.TryAdd(normalized.Replace("\u200C", string.Empty), score - 0.02);
        }
    }

    public LanguageKind Language { get; }
    public int Count => _scores.Count;

    public void AddTechnicalTerms(IEnumerable<string> terms)
    {
        foreach (var term in terms)
        {
            var t = Normalize(term);
            if (t.Length >= 2)
            {
                _techTerms.Add(t);
                _scores.TryAdd(t, 0.94);
            }
        }
    }

    public bool IsTechnical(string word) => _techTerms.Contains(Normalize(word));

    public double Score(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return 0;
        var normalized = Normalize(token);
        if (normalized.Length < 2) return 0;
        if (_scores.TryGetValue(normalized, out var score)) return score;

        // Compact ZWNJ form (e.g. می‌خواهم -> میخواهم).
        var compact = normalized.Replace("\u200C", string.Empty);
        if (compact.Length >= 2 && _scores.TryGetValue(compact, out score)) return score;

        score = ScoreStem(normalized);
        return score;
    }

    public bool IsKnown(string? token, double threshold = 0.55) => Score(token) >= threshold;

    private double ScoreStem(string word)
    {
        if (Language == LanguageKind.Persian)
        {
            string[] prefixes = { "نمی", "می" };
            foreach (var prefix in prefixes)
            {
                if (word.Length > prefix.Length + 1 && word.StartsWith(prefix, StringComparison.Ordinal))
                {
                    var rest = word[prefix.Length..];
                    if (_scores.TryGetValue(rest, out var p)) return Math.Max(0.55, p * 0.92);
                }
            }

            string[] suffixes = { "هایی", "های", "ترین", "تر", "مان", "تان", "شان", "ها", "یم", "ید", "ند", "ام", "ات", "اش", "را" };
            foreach (var suffix in suffixes)
            {
                if (word.Length > suffix.Length + 2 && word.EndsWith(suffix, StringComparison.Ordinal))
                {
                    var rest = word[..^suffix.Length];
                    if (_scores.TryGetValue(rest, out var s)) return Math.Max(0.55, s * 0.84);
                }
            }
        }
        else if (Language == LanguageKind.English)
        {
            string[] suffixes = { "'s", "ing", "est", "ed", "es", "ly", "er", "s" };
            foreach (var suffix in suffixes)
            {
                if (word.Length > suffix.Length + 2 && word.EndsWith(suffix, StringComparison.Ordinal))
                {
                    var rest = word[..^suffix.Length];
                    if (_scores.TryGetValue(rest, out var s)) return Math.Max(0.55, s * 0.82);
                }
            }
        }

        return 0;
    }

    public static string Normalize(string word)
    {
        var normalized = PersianText.NormalizeForLookup(word.Trim());
        if (normalized.All(c => PersianText.IsLatinLetter(c) || c == '\'' || c == '-'))
            return normalized.ToLowerInvariant();
        return normalized;
    }
}

/// <summary>Loads the embedded dictionaries exactly once per process.</summary>
public sealed class DictionaryStore
{
    private readonly object _lock = new();
    private LanguageDictionary? _persian;
    private LanguageDictionary? _english;
    private bool _loading;

    public LanguageDictionary Persian => _persian ?? throw new InvalidOperationException("Dictionary not loaded.");
    public LanguageDictionary English => _english ?? throw new InvalidOperationException("Dictionary not loaded.");
    public bool IsLoaded => _persian is not null && _english is not null;
    public bool IsLoading { get { lock (_lock) return _loading; } }

    public void EnsureLoaded()
    {
        if (IsLoaded) return;
        lock (_lock)
        {
            if (IsLoaded) return;
            _loading = true;
            try
            {
                var fa = ReadWords("fa_20k.txt");
                var en = ReadWords("en_20k.txt");
                var tech = ReadLines("tech_terms.txt");

                var english = new LanguageDictionary(LanguageKind.English, en);
                english.AddTechnicalTerms(tech);

                var persian = new LanguageDictionary(LanguageKind.Persian, fa);
                _english = english;
                _persian = persian;
            }
            finally
            {
                _loading = false;
            }
        }
    }

    public Task EnsureLoadedAsync() => Task.Run(EnsureLoaded);

    private static List<KeyValuePair<string, long>> ReadWords(string fileName)
    {
        var result = new List<KeyValuePair<string, long>>(22000);
        foreach (var line in ReadLines(fileName))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            int space = line.LastIndexOf(' ');
            if (space <= 0) continue;
            var word = line[..space].Trim();
            if (!long.TryParse(line[(space + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
                continue;
            if (word.Length < 2) continue;
            result.Add(new KeyValuePair<string, long>(word, count));
        }

        return result;
    }

    private static IEnumerable<string> ReadLines(string fileName)
    {
        var assembly = typeof(DictionaryStore).Assembly;
        var resource = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Embedded resource '{fileName}' was not found.");

        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            line = line.Trim();
            if (line.Length > 0) yield return line;
        }
    }
}
