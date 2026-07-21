using TrilingualChecker.Core.Detection;
using TrilingualChecker.Core.Extraction;
using TrilingualChecker.Core.Processing;
using TrilingualChecker.Core.SharePoint;

namespace TrilingualChecker.Web.Services;

public enum JobState { Idle, Running, Completed, Failed, Canceled }

/// <summary>
/// Singleton that runs the processing batch on a background task, decoupled from any Blazor circuit
/// (SPEC v2 §11.1): a dropped/refreshed connection does not kill the run, and progress/results are
/// readable by the Review page. Supports cancellation. One job at a time (internal tool).
/// </summary>
public sealed class JobManager
{
    private readonly IDocumentSource _source;
    private readonly ITextExtractor _extractor;
    private readonly LanguageDetector _detector;
    private readonly SharePointOptions _options;
    private readonly ILogger<JobManager> _logger;
    private readonly ILoggerFactory _loggerFactory;

    private CancellationTokenSource? _cts;
    private readonly object _gate = new();

    public JobManager(
        IDocumentSource source,
        ITextExtractor extractor,
        LanguageDetector detector,
        SharePointOptions options,
        ILogger<JobManager> logger,
        ILoggerFactory loggerFactory)
    {
        _source = source;
        _extractor = extractor;
        _detector = detector;
        _options = options;
        _logger = logger;
        _loggerFactory = loggerFactory;
    }

    public JobState State { get; private set; } = JobState.Idle;
    public ProcessingProgress? Progress { get; private set; }
    public ProcessingSummary? Summary { get; private set; }
    public string? Error { get; private set; }
    public bool IsConfigured => _options.IsConfigured;
    public SharePointOptions Options => _options;

    /// <summary>Raised on any state/progress change; UI subscribes and re-renders via InvokeAsync.</summary>
    public event Action? Changed;

    public bool CanStart => State is not JobState.Running && IsConfigured;

    public void Start()
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            if (State == JobState.Running)
            {
                _logger.LogWarning("Ignored start request because a job is already running.");
                return;
            }

            if (!IsConfigured)
            {
                _logger.LogWarning("Ignored start request because SharePoint configuration is incomplete. Missing keys: {MissingKeys}.", _options.GetMissingConfigurationKeys());
                return;
            }

            cts = _cts = new CancellationTokenSource();
            State = JobState.Running;
            Error = null;
            Summary = null;
            Progress = null;
        }
        _logger.LogInformation("Job started for sheet {Sheet} on drive {DriveId}.", _options.MasterlistSheet, _options.DriveId);
        Notify();

        var token = cts.Token; // snapshot: this run cancels via its own token, not a later _cts
        _ = Task.Run(async () =>
        {
            string? lastLoggedPhase = null;
            try
            {
                var svc = new ProcessingService(
                    _source,
                    _extractor,
                    _detector,
                    sheet: _options.MasterlistSheet,
                    logger: _loggerFactory.CreateLogger<ProcessingService>());
                var progress = new Progress<ProcessingProgress>(p =>
                {
                    Progress = p;
                    if (!string.Equals(lastLoggedPhase, p.Phase, StringComparison.Ordinal))
                    {
                        lastLoggedPhase = p.Phase;
                        _logger.LogInformation("Job phase changed to {Phase}.", p.Phase);
                    }

                    if (p.Done == p.Total || p.Done == 1 || p.Done % 25 == 0)
                    {
                        _logger.LogInformation(
                            "Job progress: phase {Phase}, done {Done} of {Total}, current {Current}.",
                            p.Phase,
                            p.Done,
                            p.Total,
                            p.Current);
                    }

                    Notify();
                });
                Summary = await svc.RunAsync(progress, token);
                State = JobState.Completed;
                _logger.LogInformation(
                    "Job completed. Documents: {DocumentCount}, resolved by link: {ResolvedByLink}, matched by crawl: {MatchedByCrawl}, no file: {NoFile}, ambiguous: {Ambiguous}, corrections: {Corrections}.",
                    Summary.Documents.Count,
                    Summary.ResolvedByLink,
                    Summary.MatchedByCrawl,
                    Summary.NoFile,
                    Summary.Ambiguous,
                    Summary.TrilingualCorrections);
            }
            catch (OperationCanceledException)
            {
                State = JobState.Canceled;
                _logger.LogInformation("Job canceled.");
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                State = JobState.Failed;
                _logger.LogError(ex, "Job failed with error: {Error}.", Error);
            }
            finally
            {
                Notify();
            }
        });
    }

    public void Cancel()
    {
        CancellationTokenSource? cts;
        lock (_gate) { cts = _cts; }
        _logger.LogInformation("Cancellation requested for the current job.");
        cts?.Cancel();
    }

    /// <summary>Re-derive a document's Trilingual after a reviewer edits a column (SPEC v2 §8.2).</summary>
    public void ApplyReviewEdit(DocumentResult doc)
    {
        ResultBuilder.RecomputeTrilingual(doc);
        _logger.LogInformation(
            "Review edit applied for document {DocumentNumber}. Final states: ID={Indonesia}, EN={Inggris}, ZH={China}, TRI={Trilingual}.",
            doc.DocumentNumber,
            doc.Indonesia.Final,
            doc.Inggris.Final,
            doc.China.Final,
            doc.Trilingual);
        Notify();
    }

    private void Notify() => Changed?.Invoke();
}
