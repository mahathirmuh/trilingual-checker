using System.Text.RegularExpressions;

namespace TrilingualChecker.Core.Matching;

/// <summary>
/// Title-similarity used only as a last-resort tie-break (SPEC v2 §5.4). The shared Document-Number
/// prefix is stripped first (Title = "{Document Number} - {judul}") so it does not dominate the score,
/// then a token-set Jaccard is computed. NOTE: presence-of-Link is deliberately NOT used as a tie-break.
/// </summary>
public static partial class TitleSimilarity
{
    [GeneratedRegex(@"\p{L}{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex TokenRx();

    // Version remnants left after stripping the base/full key (key.Full uses the NORMALIZED version,
    // which won't match a raw "Rev.000" in a Title). Strip them so the tie-break isn't skewed.
    [GeneratedRegex(@"REV\.?\s*\d{2,3}|_[A-Z]\d", RegexOptions.CultureInvariant)]
    private static partial Regex VersionRx();

    /// <summary>Jaccard similarity in [0,1] between a file name and a row Title, both stripped of the key.</summary>
    public static double Score(string fileName, string title, DocumentKey key)
    {
        var a = Tokens(StripKey(fileName, key));
        var b = Tokens(StripKey(title, key));
        if (a.Count == 0 || b.Count == 0) return 0;
        int inter = a.Count(b.Contains);
        int union = a.Count + b.Count - inter;
        return union == 0 ? 0 : (double)inter / union;
    }

    private static string StripKey(string s, DocumentKey key)
    {
        s = s.ToUpperInvariant();
        s = s.Replace(key.Full, " ").Replace(key.Base, " ");
        s = VersionRx().Replace(s, " "); // remove raw "Rev.000"/"_A0" remnants the literal replace missed
        return s;
    }

    private static HashSet<string> Tokens(string s) =>
        TokenRx().Matches(s.ToLowerInvariant()).Select(m => m.Value).ToHashSet();
}
