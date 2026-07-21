using System.Diagnostics;

namespace TrilingualChecker.Web.Services;

public static class TelemetryConstants
{
    public const string MeterName = "TrilingualChecker.Operations";
    public const string ActivitySourceName = "TrilingualChecker.JobManager";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);
}
