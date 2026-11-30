using System.Globalization;
using System.Text;

namespace WowLookup.Core.Search;

/// <summary>
/// Decides how well a name matches what was typed. Pure functions with no database access,
/// so the ranking rules can be tested on their own.
/// </summary>
internal static class SearchRanker
{
    /// <summary>Lowest similarity (0 to 1) a typo match needs before it is shown.</summary>
    public const double FuzzyThreshold = 0.72;

    /// <summary>Lower-case, trim, collapse runs of whitespace, and strip accents so "Ragnaros" matches "rágnaros".</summary>
    public static string Normalize(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace) sb.Append(' ');
                lastWasSpace = true;
                continue;
            }
            sb.Append(c);
            lastWasSpace = false;
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Split a normalized string into words, treating punctuation as a separator.</summary>
    public static string[] Words(string normalized)
    {
        var words = new List<string>();
        var sb = new StringBuilder();
        foreach (var c in normalized)
        {
            if (char.IsLetterOrDigit(c) || c == '\'')
            {
                sb.Append(c);
            }
            else if (sb.Length > 0)
            {
                words.Add(sb.ToString());
                sb.Clear();
            }
        }
        if (sb.Length > 0) words.Add(sb.ToString());
        return words.ToArray();
    }

    /// <summary>
    /// Rate one candidate name against the normalized query. Returns null when it should not be shown.
    /// </summary>
    public static (MatchQuality Match, double Score)? Rate(string normalizedQuery, string name)
    {
        if (normalizedQuery.Length == 0) return null;
        var n = Normalize(name);
        if (n.Length == 0) return null;

        // Shorter names win ties: "Linen Cloth" before "Linen Cloth Robe".
        var lengthBonus = 1.0 / (1 + Math.Max(0, n.Length - normalizedQuery.Length));

        if (n == normalizedQuery) return (MatchQuality.Exact, 1000 + lengthBonus);
        if (n.StartsWith(normalizedQuery, StringComparison.Ordinal)) return (MatchQuality.Prefix, 800 + lengthBonus);

        var nameWords = Words(n);
        var queryWords = Words(normalizedQuery);
        if (queryWords.Length == 0) return null;

        // Query starts at the beginning of a later word: "blade" in "Thunderfury, Blessed Blade of...".
        if (ContainsAtWordStart(n, normalizedQuery)) return (MatchQuality.WordPrefix, 650 + lengthBonus);

        // Every typed word starts some word of the name, in any order: "chest bloodfang".
        if (queryWords.Length > 1 && queryWords.All(q => nameWords.Any(w => w.StartsWith(q, StringComparison.Ordinal))))
            return (MatchQuality.AllWords, 600 + lengthBonus);

        if (normalizedQuery.Length >= 3 && n.Contains(normalizedQuery, StringComparison.Ordinal))
            return (MatchQuality.Substring, 500 + lengthBonus);

        // Typos: every typed word must closely match the start of some word in the name.
        if (normalizedQuery.Length >= 4)
        {
            var similarity = FuzzyWordsSimilarity(queryWords, nameWords);
            if (similarity >= FuzzyThreshold) return (MatchQuality.Fuzzy, 300 * similarity + lengthBonus);
        }

        return null;
    }

    /// <summary>
    /// How closely the typed words match the name's words, from 0 to 1. Each typed word is compared with the
    /// start of each name word (so a half-typed word with a typo still counts) and with the whole word.
    /// The weakest typed word decides the result, so one good word can't carry a wrong one.
    /// Typed words shorter than 3 letters must match the start of a name word exactly.
    /// </summary>
    internal static double FuzzyWordsSimilarity(string[] queryWords, string[] nameWords)
    {
        if (queryWords.Length == 0 || nameWords.Length == 0) return 0;

        var weakest = 1.0;
        foreach (var typed in queryWords)
        {
            double best;
            if (typed.Length < 3)
            {
                best = nameWords.Any(w => w.StartsWith(typed, StringComparison.Ordinal)) ? 1.0 : 0.0;
            }
            else
            {
                best = 0.0;
                foreach (var word in nameWords)
                {
                    best = Math.Max(best, Similarity(typed, word));
                    for (var len = typed.Length - 1; len <= typed.Length + 1; len++)
                    {
                        if (len <= 0 || len >= word.Length) continue;
                        best = Math.Max(best, Similarity(typed, word[..len]));
                    }
                }
            }

            weakest = Math.Min(weakest, best);
            if (weakest < FuzzyThreshold) return weakest;
        }
        return weakest;
    }

    private static double Similarity(string a, string b)
    {
        var longest = Math.Max(a.Length, b.Length);
        return longest == 0 ? 1.0 : 1.0 - (double)Distance(a, b) / longest;
    }

    private static bool ContainsAtWordStart(string name, string query)
    {
        var index = name.IndexOf(query, StringComparison.Ordinal);
        while (index > 0)
        {
            if (!char.IsLetterOrDigit(name[index - 1])) return true;
            index = name.IndexOf(query, index + 1, StringComparison.Ordinal);
        }
        return false;
    }

    /// <summary>Edit distance where swapping two neighbouring letters counts as one mistake.</summary>
    internal static int Distance(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;

        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                var value = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    value = Math.Min(value, d[i - 2, j - 2] + 1);
                d[i, j] = value;
            }
        }
        return d[a.Length, b.Length];
    }

    /// <summary>All distinct three-letter pieces of the query, used to find typo candidates.</summary>
    public static IReadOnlyList<string> Trigrams(string normalizedQuery)
    {
        var set = new List<string>();
        for (var i = 0; i + 3 <= normalizedQuery.Length; i++)
        {
            var t = normalizedQuery.Substring(i, 3);
            if (t.Contains(' ')) continue;
            if (!set.Contains(t)) set.Add(t);
        }
        return set;
    }
}
