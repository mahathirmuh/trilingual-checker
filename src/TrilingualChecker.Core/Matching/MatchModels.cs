using TrilingualChecker.Core.Models;

namespace TrilingualChecker.Core.Matching;

/// <summary>A file discovered in SharePoint/OneDrive (via Link resolution or crawl).</summary>
/// <param name="Name">File/item name used for key extraction (crawl path).</param>
/// <param name="Id">Graph driveItem id (or path) used to download content later.</param>
public sealed record SourceFile(string Name, string Id);

public enum MatchStatus
{
    /// <summary>File obtained directly by resolving the row's Link (SPEC v2 §5.1).</summary>
    ResolvedByLink,
    /// <summary>File matched to the row by version-aware key during crawl (SPEC v2 §5.2).</summary>
    MatchedByCrawl,
    /// <summary>Active row with a key but no file found.</summary>
    NoFile,
    /// <summary>One key maps to several active rows and the tie-break was inconclusive — do not guess.</summary>
    Ambiguous,
}

/// <summary>A document grouping: the matched row (if any) and its files, with a status.</summary>
public sealed class DocumentMatch
{
    public MasterlistRow? Row { get; init; }
    public List<SourceFile> Files { get; } = new();
    public MatchStatus Status { get; set; }
    public List<MasterlistRow> AmbiguousCandidates { get; } = new();
    public string? Note { get; set; }
}

/// <summary>Result of matching (SPEC v2 §5.5). Self-check: matched + nofile + ambiguous rows = active rows.</summary>
public sealed class MatchReport
{
    public List<DocumentMatch> Documents { get; } = new();
    public List<SourceFile> UnmatchedFiles { get; } = new();

    public int ResolvedByLink => Documents.Count(d => d.Status == MatchStatus.ResolvedByLink);
    public int MatchedByCrawl => Documents.Count(d => d.Status == MatchStatus.MatchedByCrawl);
    public int NoFile => Documents.Count(d => d.Status == MatchStatus.NoFile);
    public int Ambiguous => Documents.Count(d => d.Status == MatchStatus.Ambiguous);
}
