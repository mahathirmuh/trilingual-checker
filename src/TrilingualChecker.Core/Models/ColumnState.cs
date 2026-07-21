namespace TrilingualChecker.Core.Models;

/// <summary>Derived per-language column state (SPEC v2 §8.1). NeedsOcr/Unknown are "couldn't tell"
/// states that must NOT be written as "NO".</summary>
public enum ColumnState
{
    Ok,
    No,
    /// <summary>Extraction failed/empty/scanned — needs OCR or manual check.</summary>
    NeedsOcr,
    /// <summary>Enough text, but dominated by unclassifiable content — too uncertain to assert NO.</summary>
    Unknown,
}

/// <summary>Recomputed Trilingual outcome. Indeterminate when any column is not determinate.</summary>
public enum TriState { Ok, No, Indeterminate }

public static class TrilingualRule
{
    public static bool IsDeterminate(ColumnState s) => s is ColumnState.Ok or ColumnState.No;

    /// <summary>Recompute Trilingual purely from the three final column states (SPEC v2 §8.2):
    /// OK iff all three are OK; NO if all determinate but not all OK; Indeterminate if any is
    /// NeedsOcr/Unknown (left blank/flagged, never computed from provisional values).</summary>
    public static TriState From(ColumnState id, ColumnState en, ColumnState zh)
    {
        if (!IsDeterminate(id) || !IsDeterminate(en) || !IsDeterminate(zh))
            return TriState.Indeterminate;
        return id == ColumnState.Ok && en == ColumnState.Ok && zh == ColumnState.Ok
            ? TriState.Ok
            : TriState.No;
    }

    public static ColumnState FromValue(LangValue v) => v switch
    {
        LangValue.Ok => ColumnState.Ok,
        LangValue.No => ColumnState.No,
        _ => ColumnState.Unknown,
    };
}
