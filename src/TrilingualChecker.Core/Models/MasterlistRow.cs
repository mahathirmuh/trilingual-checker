using TrilingualChecker.Core.Matching;

namespace TrilingualChecker.Core.Models;

/// <summary>One row of the <c>Documents</c> sheet (SPEC §4). Only the fields the pipeline uses.</summary>
public sealed class MasterlistRow
{
    /// <summary>1-based worksheet row index (header is row 1), used to write back to the right cell.</summary>
    public int RowNumber { get; init; }

    public string DocumentNumberRaw { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;

    /// <summary>Status column blank = active; "Superseded" = inactive (SPEC §4).</summary>
    public bool IsActive { get; init; }

    /// <summary>Opaque SharePoint sharing URL. NOT a filename — but resolvable via Graph (SPEC v2 §5.1).</summary>
    public string? Link { get; init; }

    public LangValue Indonesia { get; init; }
    public LangValue Inggris { get; init; }
    public LangValue China { get; init; }

    /// <summary>Original Trilingual cell text (kept only for the change report; recomputed on export).</summary>
    public string TrilingualRaw { get; init; } = string.Empty;

    /// <summary>Parsed canonical key; null if the Document Number does not parse (SPEC §5.0).</summary>
    public DocumentKey? Key { get; init; }

    public bool HasLink => !string.IsNullOrWhiteSpace(Link);
}
