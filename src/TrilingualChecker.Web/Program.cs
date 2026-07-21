using System.Text;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Formatting.Compact;
using TrilingualChecker.Core.Detection;
using TrilingualChecker.Core.Export;
using TrilingualChecker.Core.Extraction;
using TrilingualChecker.Core.SharePoint;
using TrilingualChecker.Web.Components;
using TrilingualChecker.Web.Services;

var builder = WebApplication.CreateBuilder(args);
var serviceName = builder.Configuration["OpenTelemetry:ServiceName"] ?? "TrilingualChecker.Web";
var serviceVersion = typeof(Program).Assembly.GetName().Version?.ToString() ?? "1.0.0";
var otlpEndpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];

builder.Logging.Configure(options =>
{
    options.ActivityTrackingOptions =
        ActivityTrackingOptions.TraceId |
        ActivityTrackingOptions.SpanId |
        ActivityTrackingOptions.ParentId;
});

builder.Host.UseSerilog((context, services, loggerConfiguration) =>
{
    var useCompactJson = context.Configuration.GetValue("Serilog:UseCompactJsonConsole", !context.HostingEnvironment.IsDevelopment());

    loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", serviceName)
        .Enrich.WithProperty("Environment", context.HostingEnvironment.EnvironmentName);

    if (useCompactJson)
    {
        loggerConfiguration.WriteTo.Console(new CompactJsonFormatter());
    }
    else
    {
        loggerConfiguration.WriteTo.Console();
    }
});

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// --- SharePoint / Core services (SPEC v2 §2b/§7/§11) ---
builder.Services.Configure<SharePointOptions>(builder.Configuration.GetSection(SharePointOptions.SectionName));
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<SharePointOptions>>().Value);

// Document source: real Graph client only when configured; otherwise a safe placeholder so the app boots.
builder.Services.AddSingleton<IDocumentSource>(sp =>
{
    var opt = sp.GetRequiredService<SharePointOptions>();
    return opt.IsConfigured ? new GraphDocumentSource(opt) : new UnconfiguredDocumentSource();
});

builder.Services.AddSingleton<ITextExtractor, TextExtractor>();
builder.Services.AddSingleton(sp =>
{
    var opt = sp.GetRequiredService<SharePointOptions>();
    return new LanguageDetector(NTextCatRefiner.TryCreate(opt.NTextCatProfilePath));
});
builder.Services.AddSingleton<ApplicationMetrics>();
builder.Services.AddSingleton<SharePointConnectivityProbe>();
builder.Services.AddSingleton<WorkbookPreviewService>();
builder.Services.AddScoped<UploadCheckAnalysisService>();
builder.Services.AddSingleton<JobManager>();
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(serviceName: serviceName, serviceVersion: serviceVersion))
    .WithMetrics(metrics =>
    {
        metrics
            .AddMeter(TelemetryConstants.MeterName)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation();

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            metrics.AddOtlpExporter(options => options.Endpoint = new Uri(otlpEndpoint));
        }
    })
    .WithTracing(tracing =>
    {
        tracing
            .AddSource(TelemetryConstants.ActivitySourceName)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            tracing.AddOtlpExporter(options => options.Endpoint = new Uri(otlpEndpoint));
        }
    });
builder.Services.AddHealthChecks()
    .AddCheck("self", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy("Application is running."), tags: ["live"])
    .AddCheck<SharePointConfigurationHealthCheck>("sharepoint_configuration", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy, tags: ["ready"])
    .AddCheck<SharePointConnectivityHealthCheck>("sharepoint_connectivity", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy, tags: ["ready"]);

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseSerilogRequestLogging();
app.UseHttpsRedirection();
app.UseAntiforgery();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("live"),
    ResponseWriter = HealthCheckJsonResponseWriter.WriteAsync
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready"),
    ResponseWriter = HealthCheckJsonResponseWriter.WriteAsync
});
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// --- Download endpoints: output is produced on demand and downloaded locally (SPEC v2 §8.4) ---
app.MapGet("/download/masterlist", (JobManager jm) =>
{
    var s = jm.Summary;
    if (s?.MasterlistBytes is null) return Results.NotFound("No completed job.");
    var bytes = new ExcelExporter().Export(s.MasterlistBytes, s.Documents, jm.Options.MasterlistSheet);
    return Results.File(bytes,
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "Masterlist - Auto-filled.xlsx");
});

app.MapGet("/download/report", (JobManager jm) =>
{
    var s = jm.Summary;
    if (s is null) return Results.NotFound("No completed job.");
    var csv = CsvReporter.Write(s.Documents);
    return Results.File(Encoding.UTF8.GetBytes(csv), "text/csv", "changes-report.csv");
});

app.MapGet("/metrics", (ApplicationMetrics metrics) => Results.Json(metrics.GetSnapshot()));

app.Run();
