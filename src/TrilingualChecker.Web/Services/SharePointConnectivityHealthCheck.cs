using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace TrilingualChecker.Web.Services;

public sealed class SharePointConnectivityHealthCheck : IHealthCheck
{
    private readonly SharePointConnectivityProbe _probe;

    public SharePointConnectivityHealthCheck(SharePointConnectivityProbe probe)
    {
        _probe = probe;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var result = await _probe.ProbeAsync(cancellationToken);

        if (result.IsSkipped)
        {
            return HealthCheckResult.Healthy(result.Description);
        }

        if (result.IsHealthy)
        {
            var data = new Dictionary<string, object>
            {
                ["driveName"] = result.DriveName ?? string.Empty,
                ["folderName"] = result.FolderName ?? string.Empty,
                ["masterlistName"] = result.MasterlistName ?? string.Empty
            };

            return HealthCheckResult.Healthy(result.Description, data);
        }

        return new HealthCheckResult(
            context.Registration.FailureStatus,
            result.Description,
            data: new Dictionary<string, object>
            {
                ["errorType"] = result.ErrorType ?? string.Empty,
                ["errorMessage"] = result.ErrorMessage ?? string.Empty
            });
    }
}
