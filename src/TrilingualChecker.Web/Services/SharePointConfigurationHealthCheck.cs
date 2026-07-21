using Microsoft.Extensions.Diagnostics.HealthChecks;
using TrilingualChecker.Core.SharePoint;

namespace TrilingualChecker.Web.Services;

public sealed class SharePointConfigurationHealthCheck : IHealthCheck
{
    private readonly SharePointOptions _options;

    public SharePointConfigurationHealthCheck(SharePointOptions options)
    {
        _options = options;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var missing = _options.GetMissingConfigurationKeys();
        if (missing.Count == 0)
        {
            return Task.FromResult(HealthCheckResult.Healthy("SharePoint configuration is complete."));
        }

        var data = new Dictionary<string, object>
        {
            ["missingKeys"] = missing,
            ["section"] = SharePointOptions.SectionName
        };

        return Task.FromResult(new HealthCheckResult(
            context.Registration.FailureStatus,
            "SharePoint configuration is incomplete.",
            data: data));
    }
}
