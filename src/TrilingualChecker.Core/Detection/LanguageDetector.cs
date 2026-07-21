using System.Text;
using System.Text.RegularExpressions;

namespace TrilingualChecker.Core.Detection;

/// <summary>
/// Core trilingual presence detector (SPEC v2 §7). Chinese is deterministic by Han script;
/// Indonesian vs English by function-word scoring (optionally reinforced by an
/// <see cref="ILatinRefiner"/>); low-signal segments are flagged "unknown", never coerced.
/// </summary>
/// <remarks>
/// Corrections over SPEC v1, all verified on .NET:
/// - Han is stripped rune-by-rune (StripHan) so it is symmetric with CountHan and safe for the
///   supplementary plane (Ext B). A regex char-class literal \uXXXXX cannot match a supplementary
///   code point in .NET, so the v1 strip regex both missed Ext B and would mis-handle a naive fix.
/// - All three accumulators are rounded with Math.Round (v1 truncated "en", biasing it low).
/// - Shares() is computed once per Present() (v1 allocated it three times).
/// - Empty/failed extraction is tracked via <see cref="ExtractionStatus"/>, not silently 0/0/0.
/// </remarks>
public sealed partial class LanguageDetector
{
    private readonly ILatinRefiner _refiner;

    public LanguageDetector(ILatinRefiner? refiner = null) =>
        _refiner = refiner ?? NullLatinRefiner.Instance;

    // --- Han (Chinese) ---------------------------------------------------------------------

    public static bool IsHan(int c) =>
        (c >= 0x3400 && c <= 0x4DBF) ||   // CJK Ext A
        (c >= 0x4E00 && c <= 0x9FFF) ||   // CJK Unified
        (c >= 0xF900 && c <= 0xFAFF) ||   // Compatibility Ideographs
        (c >= 0x20000 && c <= 0x2A6DF);   // CJK Ext B (supplementary plane)

    public static int CountHan(string text)
    {
        int n = 0;
        foreach (var r in text.EnumerateRunes())
            if (IsHan(r.Value)) n++;
        return n;
    }

    /// <summary>Replace every Han rune with a space, rune-based so it stays consistent with
    /// <see cref="CountHan"/> across the supplementary plane.</summary>
    public static string StripHan(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var r in text.EnumerateRunes())
            sb.Append(IsHan(r.Value) ? ' ' : r.ToString());
        return sb.ToString();
    }

    // --- Compiled regexes ------------------------------------------------------------------

    [GeneratedRegex(@"\p{L}+")] private static partial Regex WordsRx();
    [GeneratedRegex(@"\p{L}")] private static partial Regex LetterRx();
    [GeneratedRegex(@"[\r\n]+|(?<=[.!?。！？;:])\s+")] private static partial Regex SegmentRx();
    [GeneratedRegex(@"\s+")] private static partial Regex WhitespaceRx();

    // --- Classification --------------------------------------------------------------------

    /// <summary>Classify one Han-stripped Latin segment as "id" | "en" | "mixed" | "unknown".</summary>
    public string ClassifyLatin(string seg)
    {
        var words = WordsRx().Matches(seg.ToLowerInvariant()).Select(m => m.Value).ToList();
        if (words.Count == 0) return "unknown";

        int id = words.Count(StopWords.Id.Contains);
        int en = words.Count(StopWords.En.Contains);

        // No function-word signal: try the optional refiner (NTextCat) before giving up.
        if (id == 0 && en == 0)
            return _refiner.Refine(seg) ?? "unknown";

        int lo = Math.Min(id, en), hi = Math.Max(id, en);
        if (lo > 0 && (double)lo / hi >= 0.5) return "mixed";
        // A genuine nonzero tie is already "mixed" above, so '>' is correct here.
        return id > en ? "id" : "en";
    }

    // --- Analysis --------------------------------------------------------------------------

    /// <summary>Analyze one extracted text blob. <paramref name="status"/> carries the extraction
    /// outcome (e.g. NeedsOcr for a scanned PDF) so callers never confuse "no text" with "no language".</summary>
    public LangResult Analyze(string? text, ExtractionStatus status = ExtractionStatus.Ok)
    {
        text = (text ?? string.Empty).Replace(' ', ' ');
        var r = new LangResult { Status = status };
        r.Counts["zh"] = CountHan(text);

        var latin = StripHan(text);
        var segs = SegmentRx().Split(latin)
            .Select(s => s.Trim())
            .Where(s => LetterRx().IsMatch(s))
            .ToList();
        r.Segments = segs.Count;

        double idC = 0, enC = 0, unkC = 0;
        foreach (var seg in segs)
        {
            int letters = LetterRx().Matches(seg).Count;
            int nWords = WordsRx().Matches(seg).Count;
            switch (ClassifyLatin(seg))
            {
                case "id":
                    idC += letters;
                    break;
                case "en":
                    enC += letters;
                    break;
                case "mixed":
                    idC += letters / 2.0;
                    enC += letters / 2.0;
                    if (seg.Length > 14) r.Flags.Add(new LangFlag("mixed", Clip(seg)));
                    break;
                default: // unknown
                    unkC += letters;
                    if (nWords >= 4 && seg.Length > 20) r.Flags.Add(new LangFlag("unknown", Clip(seg)));
                    break;
            }
        }

        // Consistent rounding for all three (v1 truncated 'en').
        r.Counts["id"] = (int)Math.Round(idC, MidpointRounding.AwayFromZero);
        r.Counts["en"] = (int)Math.Round(enC, MidpointRounding.AwayFromZero);
        r.Counts["unknown"] = (int)Math.Round(unkC, MidpointRounding.AwayFromZero);
        r.TotalLetters = r.Counts.Values.Sum();

        // No letters and no Han at all on a supposedly-OK extraction => empty (e.g. scanned page
        // whose adapter did not already flag NeedsOcr). Never let this fall through to NO/NO/NO.
        if (r.TotalLetters == 0 && status == ExtractionStatus.Ok)
            r.Status = ExtractionStatus.Empty;

        return r;
    }

    /// <summary>Combine the per-file results of one document into a single status (SPEC v2 §7.3).
    /// Propagates the worst extraction status so a partially-unreadable document is flagged, not hidden.</summary>
    public LangResult Aggregate(IEnumerable<LangResult> parts)
    {
        var a = new LangResult();
        var worst = ExtractionStatus.Ok;
        foreach (var p in parts)
        {
            foreach (var k in a.Counts.Keys.ToList())
                a.Counts[k] += p.Counts[k];
            a.Segments += p.Segments;
            a.Flags.AddRange(p.Flags);
            if (p.Status > worst) worst = p.Status;
            if (p.Status == ExtractionStatus.NeedsOcr)
                a.Flags.Add(new LangFlag("NEEDS_OCR", string.Empty));
        }
        a.Status = worst;
        a.TotalLetters = a.Counts.Values.Sum();
        return a;
    }

    public static string Clip(string s, int n = 90)
    {
        s = WhitespaceRx().Replace(s, " ").Trim();
        return s.Length <= n ? s : s[..(n - 1)] + "…";
    }
}
