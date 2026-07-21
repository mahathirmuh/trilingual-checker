using System.Runtime.CompilerServices;
using System.Text;
using Azure.Identity;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using TrilingualChecker.Core.Matching;

namespace TrilingualChecker.Core.SharePoint;

/// <summary>
/// SharePoint/OneDrive document source via Microsoft Graph, app-only auth (SPEC v2 §2b/§5).
/// Read-only: downloads content; never writes back (output is downloaded locally, §8.4).
/// Cannot be exercised without a real tenant; verified to compile against Graph SDK v6.
/// </summary>
public sealed class GraphDocumentSource : IDocumentSource
{
    private readonly GraphServiceClient _graph;
    private readonly SharePointOptions _opt;

    public GraphDocumentSource(SharePointOptions opt)
    {
        _opt = opt;
        var credential = new ClientSecretCredential(opt.TenantId, opt.ClientId, opt.ClientSecret);
        _graph = new GraphServiceClient(credential, new[] { "https://graph.microsoft.com/.default" });
    }

    /// <summary>Test/DI constructor with a pre-built client.</summary>
    public GraphDocumentSource(GraphServiceClient graph, SharePointOptions opt)
    {
        _graph = graph;
        _opt = opt;
    }

    public async Task<Stream> OpenMasterlistAsync(CancellationToken ct = default)
    {
        var stream = await _graph.Drives[_opt.DriveId].Items[_opt.MasterlistItemId].Content
            .GetAsync(cancellationToken: ct);
        return stream ?? throw new InvalidOperationException("Masterlist content was empty.");
    }

    public async Task<ResolvedFile?> ResolveLinkAsync(string link, CancellationToken ct = default)
    {
        try
        {
            var shareId = EncodeShareId(link);
            var item = await _graph.Shares[shareId].DriveItem.GetAsync(cancellationToken: ct);
            if (item?.Id is null) return null;

            // The shared item usually lives in a different drive; use its own ParentReference.DriveId.
            // Do NOT guess the configured drive when it is missing — return null so the caller falls
            // back to crawl rather than 404-ing against the wrong drive.
            var driveId = item.ParentReference?.DriveId;
            if (driveId is null) return null;

            var name = item.Name ?? item.Id;
            return new ResolvedFile(name, item.Id, token =>
                DownloadByIdAsync(driveId, item.Id, token));
        }
        catch
        {
            return null; // expired / access denied — caller falls back to crawl
        }
    }

    public async IAsyncEnumerable<SourceFile> CrawlAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        var queue = new Queue<string>();
        queue.Enqueue(_opt.DocumentFolderItemId);

        while (queue.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var folderId = queue.Dequeue();

            var page = await _graph.Drives[_opt.DriveId].Items[folderId].Children
                .GetAsync(cancellationToken: ct);

            while (page is not null)
            {
                foreach (var item in page.Value ?? new List<DriveItem>())
                {
                    if (item.Folder is not null && item.Id is not null)
                        queue.Enqueue(item.Id);
                    else if (item.File is not null && item.Id is not null && item.Name is not null)
                        yield return new SourceFile(item.Name, item.Id);
                }

                if (string.IsNullOrEmpty(page.OdataNextLink)) break;
                page = await _graph.Drives[_opt.DriveId].Items[folderId].Children
                    .WithUrl(page.OdataNextLink).GetAsync(cancellationToken: ct);
            }
        }
    }

    public Task<Stream> DownloadAsync(SourceFile file, CancellationToken ct = default) =>
        DownloadByIdAsync(_opt.DriveId, file.Id, ct);

    private async Task<Stream> DownloadByIdAsync(string driveId, string itemId, CancellationToken ct)
    {
        var stream = await _graph.Drives[driveId].Items[itemId].Content.GetAsync(cancellationToken: ct);
        return stream ?? Stream.Null;
    }

    /// <summary>Encode a sharing URL into a Graph share id ("u!" + unpadded base64url), per the
    /// Graph "shares" API (SPEC v2 §5.1).</summary>
    public static string EncodeShareId(string url)
    {
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(url))
            .TrimEnd('=').Replace('/', '_').Replace('+', '-');
        return "u!" + b64;
    }
}
