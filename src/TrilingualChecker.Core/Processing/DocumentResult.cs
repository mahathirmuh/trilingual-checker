using TrilingualChecker.Core.Detection;
using TrilingualChecker.Core.Matching;
using TrilingualChecker.Core.Models;

namespace TrilingualChecker.Core.Processing;

/// <summary>One language column's old/detected/final state for a document (SPEC v2 §8.1).</summary>
public sealed class LangColumn
{
    public LangValue Old { get; init; }
    public ColumnState Detected { get; init; }
    public double SharePercent { get; init; }

    /// <summary>True when the masterlist already had a value and the detector disagrees — surfaced
    /// for human decision via the *_AUTO + CONFLICT columns; the old value is NOT overwritten.</summary>
    public bool Conflict { get; init; }

    /// <summary>The value currently considered final: the existing value if present, otherwise the
    /// detected one. Drives the Trilingual recompute until the reviewer changes it.</summary>
    public ColumnState Final { get; set; }

    /// <summary>Suggested auto value written to the *_AUTO column when there is a conflict.</summary>
    public ColumnState? AutoSuggestion { get; init; }
}

/// <summary>Per-document outcome assembled from matching + detection (SPEC v2 §8).</summary>
public sealed class DocumentResult
{
    public required string DocumentNumber { get; init; }
    public int RowNumber { get; init; }
    public MatchStatus MatchStatus { get; init; }
    public List<string> Files { get; } = new();
    public ExtractionStatus Extraction { get; init; }

    public required LangColumn Indonesia { get; init; }
    public required LangColumn Inggris { get; init; }
    public required LangColumn China { get; init; }

    public TriState Trilingual { get; set; }
    public string OldTrilingualRaw { get; init; } = string.Empty;

    /// <summary>True when the recomputed Trilingual differs from the old flag (an Appendix-A correction).</summary>
    public bool TrilingualCorrected { get; set; }

    public List<LangFlag> Flags { get; } = new();

    public bool HasConflict => Indonesia.Conflict || Inggris.Conflict || China.Conflict;
    public bool NeedsReview => HasConflict
        || Flags.Any(f => f.Type is "mixed" or "unknown" or "NEEDS_OCR")
        || MatchStatus == MatchStatus.Ambiguous
        || Extraction != ExtractionStatus.Ok;
}
