using Azure.Identity;
using Microsoft.Graph;
using TrilingualChecker.Core.SharePoint;

namespace TrilingualChecker.Web.Services;

public sealed class SharePointConnectivityProbe
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    private readonly SharePointOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ConnectivityProbeResult? _cached;
    private DateTimeOffset _cachedUntil;

    public SharePointConnectivityProbe(SharePointOptions options)
    {
        _options = options;
    }

    public async Task<ConnectivityProbeResult> ProbeAsync(CancellationToken ct = default)
    {
        if (!_options.IsConfigured)
        {
            return ConnectivityProbeResult.Skipped("Connectivity probe skipped because SharePoint configuration is incomplete.");
        }

        var now = DateTimeOffset.UtcNow;
        var cached = _cached;
        if (cached is not null && now < _cachedUntil)
        {
            return cached;
        }

        await _gate.WaitAsync(ct);
        try
        {
            now = DateTimeOffset.UtcNow;
            cached = _cached;
            if (cached is not null && now < _cachedUntil)
            {
                return cached;
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(ProbeTimeout);

            var graph = CreateGraphClient(_options);
            var drive = await graph.Drives[_options.DriveId]
                .GetAsync(request =>
                {
                    request.QueryParameters.Select = ["id", "name", "driveType"];
                }, timeoutCts.Token);

            var folder = await graph.Drives[_options.DriveId].Items[_options.DocumentFolderItemId]
                .GetAsync(request =>
                {
                    request.QueryParameters.Select = ["id", "name", "folder"];
                }, timeoutCts.Token);

            var masterlist = await graph.Drives[_options.DriveId].Items[_options.MasterlistItemId]
                .GetAsync(request =>
                {
                    request.QueryParameters.Select = ["id", "name", "file"];
                }, timeoutCts.Token);

            cached = ConnectivityProbeResult.Healthy(
                drive?.Name ?? _options.DriveId,
                folder?.Name ?? _options.DocumentFolderItemId,
                masterlist?.Name ?? _options.MasterlistItemId);
            _cached = cached;
            _cachedUntil = now.Add(CacheDuration);
            return cached;
        }
        catch (Exception ex)
        {
            cached = ConnectivityProbeResult.Unhealthy(ex.GetType().Name, ex.Message);
            _cached = cached;
            _cachedUntil = now.Add(CacheDuration);
            return cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static GraphServiceClient CreateGraphClient(SharePointOptions options)
    {
        var credential = new ClientSecretCredential(options.TenantId, options.ClientId, options.ClientSecret);
        return new GraphServiceClient(credential, ["https://graph.microsoft.com/.default"]);
    }
}

public sealed record ConnectivityProbeResult(
    bool IsHealthy,
    bool IsSkipped,
    string Description,
    string? DriveName = null,
    string? FolderName = null,
    string? MasterlistName = null,
    string? ErrorType = null,
    string? ErrorMessage = null)
{
    public static ConnectivityProbeResult Healthy(string driveName, string folderName, string masterlistName) =>
        new(true, false, "SharePoint connectivity probe succeeded.", driveName, folderName, masterlistName);

    public static ConnectivityProbeResult Skipped(string description) =>
        new(false, true, description);

    public static ConnectivityProbeResult Unhealthy(string errorType, string errorMessage) =>
        new(false, false, "SharePoint connectivity probe failed.", ErrorType: errorType, ErrorMessage: errorMessage);
}
