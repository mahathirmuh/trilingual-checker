using TrilingualChecker.Core.Matching;

namespace TrilingualChecker.Core.SharePoint;

/// <summary>
/// Abstraction over the document source (SPEC v2 §3/§5). The orchestrator depends only on this, so it
/// is unit-testable with a fake; <see cref="GraphDocumentSource"/> is the SharePoint/OneDrive impl.
/// </summary>
public interface IDocumentSource
{
    /// <summary>Open the masterlist workbook for reading.</summary>
    Task<Stream> OpenMasterlistAsync(CancellationToken ct = default);

    /// <summary>Resolve a row's opaque SharePoint sharing URL to its file content (Path A, §5.1).
    /// Returns null if the link cannot be resolved (expired / access denied); caller falls back to crawl.</summary>
    Task<ResolvedFile?> ResolveLinkAsync(string link, CancellationToken ct = default);

    /// <summary>Enumerate all files in the configured document folder/library (Path B crawl, §5.2).</summary>
    IAsyncEnumerable<SourceFile> CrawlAsync(CancellationToken ct = default);

    /// <summary>Download the content of a crawled file.</summary>
    Task<Stream> DownloadAsync(SourceFile file, CancellationToken ct = default);
}

/// <summary>A file resolved directly from a Link, with its content already available to open.</summary>
/// <param name="Name">Resolved item name.</param>
/// <param name="Id">Resolved driveItem id.</param>
/// <param name="OpenContent">Opens the file content stream (deferred so the caller controls lifetime).</param>
public sealed record ResolvedFile(string Name, string Id, Func<CancellationToken, Task<Stream>> OpenContent);
