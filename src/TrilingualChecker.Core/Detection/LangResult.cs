namespace TrilingualChecker.Core.Detection;

/// <summary>
/// Outcome of trying to obtain text from a file. Ordering matters: higher = worse,
/// so <see cref="LanguageDetector.Aggregate"/> can propagate the worst status of a
/// multi-file document. NEEDS_OCR / EMPTY / ERROR must NOT be silently mapped to "NO"
/// (SPEC v2 §6/§8.1).
/// </summary>
public enum ExtractionStatus
{
    Ok = 0,
    Empty = 1,
    NeedsOcr = 2,
    Error = 3,
}

/// <summary>A reviewer-facing note attached to a detection result.</summary>
/// <param name="Type">"mixed" | "unknown" | "NEEDS_OCR" | "ERROR".</param>
/// <param name="Text">A clipped snippet of the offending segment (may be empty).</param>
public readonly record struct LangFlag(string Type, string Text);

/// <summary>
/// Per-file (or aggregated per-document) language presence result. See SPEC v2 §7.3.
/// </summary>
public sealed class LangResult
{
    /// <summary>
    /// Minimum letters required before <see cref="Present"/> shares are trusted enough
    /// to assert a "NO". Below this the document is treated as low-evidence (NEEDS_OCR /
    /// blank), not "NO". Calibrate against the gold set (SPEC v2 §11.6).
    /// </summary>
    public const int MinEvidenceLetters = 40;

    /// <summary>Minimum Han runes before zh is considered genuinely "present" — guards against
    /// a stray stamp/name (1–2 Han chars) flipping zh to present (SPEC v2 §7.3, finding algo-6).</summary>
    public const int MinHanRunes = 3;

    public Dictionary<string, int> Counts { get; } = new()
    {
        ["id"] = 0,
        ["en"] = 0,
        ["zh"] = 0,
        ["unknown"] = 0,
    };

    public int TotalLetters { get; set; }
    public int Segments { get; set; }
    public List<LangFlag> Flags { get; } = new();
    public ExtractionStatus Status { get; set; } = ExtractionStatus.Ok;

    public Dictionary<string, double> Shares() =>
        Counts.ToDictionary(k => k.Key, k => TotalLetters == 0 ? 0d : (double)k.Value / TotalLetters);

    /// <summary>True only when extraction succeeded AND there is enough text to trust shares.</summary>
    public bool HasEvidence => Status == ExtractionStatus.Ok && TotalLetters >= MinEvidenceLetters;

    /// <summary>Per-language presence at the given share threshold. zh additionally requires an
    /// absolute minimum of Han runes. Shares() is computed once (avoids the v1 triple-allocation).</summary>
    public Dictionary<string, bool> Present(double min = 0.02)
    {
        var s = Shares();
        return new()
        {
            ["id"] = s["id"] >= min,
            ["en"] = s["en"] >= min,
            ["zh"] = s["zh"] >= min && Counts["zh"] >= MinHanRunes,
        };
    }

    public bool IsTrilingual(double min = 0.02)
    {
        var p = Present(min);
        return p["id"] && p["en"] && p["zh"];
    }
}
