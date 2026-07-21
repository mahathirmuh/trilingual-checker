using System.Diagnostics;
using System.Diagnostics.Metrics;
using TrilingualChecker.Core.Processing;

namespace TrilingualChecker.Web.Services;

public sealed class ApplicationMetrics
{
    private readonly object _gate = new();
    private readonly Meter _meter = new("TrilingualChecker.Operations", "1.0.0");
    private readonly Counter<long> _jobsStartedCounter;
    private readonly Counter<long> _jobsCompletedCounter;
    private readonly Counter<long> _jobsFailedCounter;
    private readonly Counter<long> _jobsCanceledCounter;
    private readonly Counter<long> _documentsProcessedCounter;
    private readonly Counter<long> _reviewEditsCounter;
    private readonly Counter<long> _trilingualCorrectionsCounter;
    private readonly Histogram<double> _jobDurationMsHistogram;

    private long _jobsStarted;
    private long _jobsCompleted;
    private long _jobsFailed;
    private long _jobsCanceled;
    private long _documentsProcessed;
    private long _reviewEdits;
    private long _trilingualCorrections;
    private int _runningJobs;
    private double _lastJobDurationMs;
    private string _lastJobState = JobState.Idle.ToString();
    private string? _lastJobId;
    private DateTimeOffset? _lastJobStartedAtUtc;
    private DateTimeOffset? _lastJobCompletedAtUtc;

    public ApplicationMetrics()
    {
        _jobsStartedCounter = _meter.CreateCounter<long>("trilingual_checker.jobs.started");
        _jobsCompletedCounter = _meter.CreateCounter<long>("trilingual_checker.jobs.completed");
        _jobsFailedCounter = _meter.CreateCounter<long>("trilingual_checker.jobs.failed");
        _jobsCanceledCounter = _meter.CreateCounter<long>("trilingual_checker.jobs.canceled");
        _documentsProcessedCounter = _meter.CreateCounter<long>("trilingual_checker.documents.processed");
        _reviewEditsCounter = _meter.CreateCounter<long>("trilingual_checker.review.edits");
        _trilingualCorrectionsCounter = _meter.CreateCounter<long>("trilingual_checker.trilingual.corrections");
        _jobDurationMsHistogram = _meter.CreateHistogram<double>("trilingual_checker.jobs.duration.ms");

        _meter.CreateObservableGauge("trilingual_checker.jobs.running", () => _runningJobs);
        _meter.CreateObservableGauge("trilingual_checker.jobs.last_duration.ms", () => _lastJobDurationMs);
    }

    public void RecordJobStarted(string jobId, string? driveId, string sheet)
    {
        var startedAt = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            _jobsStarted++;
            _runningJobs = 1;
            _lastJobId = jobId;
            _lastJobState = JobState.Running.ToString();
            _lastJobStartedAtUtc = startedAt;
            _lastJobCompletedAtUtc = null;
        }

        _jobsStartedCounter.Add(1, CreateTags(jobId, driveId, sheet));
    }

    public void RecordJobCompleted(string jobId, string? driveId, string sheet, ProcessingSummary summary, TimeSpan duration)
    {
        var completedAt = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            _jobsCompleted++;
            _runningJobs = 0;
            _documentsProcessed += summary.Documents.Count;
            _trilingualCorrections += summary.TrilingualCorrections;
            _lastJobId = jobId;
            _lastJobState = JobState.Completed.ToString();
            _lastJobDurationMs = duration.TotalMilliseconds;
            _lastJobCompletedAtUtc = completedAt;
        }

        var tags = CreateTags(jobId, driveId, sheet);
        _jobsCompletedCounter.Add(1, tags);
        _documentsProcessedCounter.Add(summary.Documents.Count, tags);
        _trilingualCorrectionsCounter.Add(summary.TrilingualCorrections, tags);
        _jobDurationMsHistogram.Record(duration.TotalMilliseconds, tags);
    }

    public void RecordJobFailed(string jobId, string? driveId, string sheet, TimeSpan duration)
    {
        var completedAt = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            _jobsFailed++;
            _runningJobs = 0;
            _lastJobId = jobId;
            _lastJobState = JobState.Failed.ToString();
            _lastJobDurationMs = duration.TotalMilliseconds;
            _lastJobCompletedAtUtc = completedAt;
        }

        var tags = CreateTags(jobId, driveId, sheet);
        _jobsFailedCounter.Add(1, tags);
        _jobDurationMsHistogram.Record(duration.TotalMilliseconds, tags);
    }

    public void RecordJobCanceled(string jobId, string? driveId, string sheet, TimeSpan duration)
    {
        var completedAt = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            _jobsCanceled++;
            _runningJobs = 0;
            _lastJobId = jobId;
            _lastJobState = JobState.Canceled.ToString();
            _lastJobDurationMs = duration.TotalMilliseconds;
            _lastJobCompletedAtUtc = completedAt;
        }

        var tags = CreateTags(jobId, driveId, sheet);
        _jobsCanceledCounter.Add(1, tags);
        _jobDurationMsHistogram.Record(duration.TotalMilliseconds, tags);
    }

    public void RecordReviewEdit(string documentNumber)
    {
        lock (_gate)
        {
            _reviewEdits++;
        }

        _reviewEditsCounter.Add(1, new TagList { { "document_number", documentNumber } });
    }

    public MetricsSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return new MetricsSnapshot(
                _jobsStarted,
                _jobsCompleted,
                _jobsFailed,
                _jobsCanceled,
                _documentsProcessed,
                _reviewEdits,
                _trilingualCorrections,
                _runningJobs,
                _lastJobState,
                _lastJobId,
                _lastJobDurationMs,
                _lastJobStartedAtUtc,
                _lastJobCompletedAtUtc);
        }
    }

    private static TagList CreateTags(string jobId, string? driveId, string sheet)
    {
        var tags = new TagList
        {
            { "job_id", jobId },
            { "sheet", sheet }
        };

        if (!string.IsNullOrWhiteSpace(driveId))
        {
            tags.Add("drive_id", driveId);
        }

        return tags;
    }
}

public sealed record MetricsSnapshot(
    long JobsStarted,
    long JobsCompleted,
    long JobsFailed,
    long JobsCanceled,
    long DocumentsProcessed,
    long ReviewEdits,
    long TrilingualCorrections,
    int RunningJobs,
    string LastJobState,
    string? LastJobId,
    double LastJobDurationMs,
    DateTimeOffset? LastJobStartedAtUtc,
    DateTimeOffset? LastJobCompletedAtUtc);
