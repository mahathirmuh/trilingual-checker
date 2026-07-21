using TrilingualChecker.Core.Matching;
using TrilingualChecker.Core.SharePoint;

namespace TrilingualChecker.Web.Services;

/// <summary>Placeholder used until SharePoint is configured (SPEC v2 §2b). Throws a friendly error on
/// any use so the app starts cleanly without credentials and the UI can show "not configured".</summary>
public sealed class UnconfiguredDocumentSource : IDocumentSource
{
    private const string Message = "SharePoint is not configured. Set the SharePoint:* settings (TenantId, ClientId, ClientSecret, DriveId, item ids) via user-secrets or environment.";

    public Task<Stream> OpenMasterlistAsync(CancellationToken ct = default) => throw new InvalidOperationException(Message);
    public Task<ResolvedFile?> ResolveLinkAsync(string link, CancellationToken ct = default) => throw new InvalidOperationException(Message);
    public IAsyncEnumerable<SourceFile> CrawlAsync(CancellationToken ct = default) => throw new InvalidOperationException(Message);
    public Task<Stream> DownloadAsync(SourceFile file, CancellationToken ct = default) => throw new InvalidOperationException(Message);
}
