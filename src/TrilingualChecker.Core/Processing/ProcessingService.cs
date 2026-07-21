using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using TrilingualChecker.Core.Detection;
using TrilingualChecker.Core.Extraction;
using TrilingualChecker.Core.Masterlist;
using TrilingualChecker.Core.Matching;
using TrilingualChecker.Core.Models;
using TrilingualChecker.Core.SharePoint;

namespace TrilingualChecker.Core.Processing;

public sealed record ProcessingProgress(string Phase, int Done, int Total, string? Current = null);

public sealed class ProcessingSummary
{
    public List<DocumentResult> Documents { get; } = new();
    public List<string> UnmatchedFiles { get; } = new();
    public List<string> Warnings { get; } = new();

    /// <summary>Bytes of the masterlist as read, kept so export can modify a copy (SPEC v2 §8.4).</summary>
    public byte[]? MasterlistBytes { get; set; }

    public int ActiveCount { get; set; }
    public int UniqueBaseCount { get; set; }
    public int UniqueFullKeyCount { get; set; }
    public int ResolvedByLink { get; set; }
    public int MatchedByCrawl { get; set; }
    public int NoFile { get; set; }
    public int Ambiguous { get; set; }
    public int TrilingualCorrections => Documents.Count(d => d.TrilingualCorrected);
}

/// <summary>
/// End-to-end orchestration (SPEC v2 §3/§5/§11): load masterlist → resolve Links (Path A) → crawl &amp;
/// match the rest (Path B) → per document download/extract/detect/aggregate → build results. Streams
/// each file (download → analyze → discard) to bound memory, runs bounded-parallel, and is cancelable.
/// </summary>
public sealed class ProcessingService
{
    private readonly IDocumentSource _source;
    private readonly ITextExtractor _extractor;
    private readonly LanguageDetector _detector;
    private readonly MasterlistLoader _loader;
    private readonly Matcher _matcher;
    private readonly string _sheet;
    private readonly int _maxParallelism;
    private readonly ILogger<ProcessingService>? _logger;

    public ProcessingService(
        IDocumentSource source,
        ITextExtractor extractor,
        LanguageDetector detector,
        MasterlistLoader? loader = null,
        Matcher? matcher = null,
        string sheet = MasterlistLoader.DefaultSheet,
        int maxParallelism = 4,
        ILogger<ProcessingService>? logger = null)
    {
        _source = source;
        _extractor = extractor;
        _detector = detector;
        _loader = loader ?? new MasterlistLoader();
        _matcher = matcher ?? new Matcher();
        _sheet = sheet;
        _maxParallelism = Math.Max(1, maxParallelism);
        _logger = logger;
    }

    public async Task<ProcessingSummary> RunAsync(
        IProgress<ProcessingProgress>? progress = null,
        CancellationToken ct = default)
    {
        var summary = new ProcessingSummary();
        _logger?.LogInformation("Processing run started for sheet {Sheet} with max parallelism {MaxParallelism}.", _sheet, _maxParallelism);

        // 1. Masterlist (buffer to a seekable stream for ClosedXML).
        progress?.Report(new ProcessingProgress("Loading masterlist", 0, 1));
        MasterlistData data;
        await using (var raw = await _source.OpenMasterlistAsync(ct))
        using (var buffered = await BufferAsync(raw, ct))
        {
            summary.MasterlistBytes = buffered.ToArray(); // kept for export (§8.4); source never written
            data = _loader.Load(buffered, _sheet);
        }

        summary.Warnings.AddRange(data.Warnings);
        summary.ActiveCount = data.ActiveCount;
        summary.UniqueBaseCount = data.UniqueBaseCount;
        summary.UniqueFullKeyCount = data.UniqueFullKeyCount;
        _logger?.LogInformation(
            "Masterlist loaded. Active rows: {ActiveCount}, unique base keys: {UniqueBaseCount}, unique full keys: {UniqueFullKeyCount}, warnings: {WarningCount}.",
            summary.ActiveCount,
            summary.UniqueBaseCount,
            summary.UniqueFullKeyCount,
            summary.Warnings.Count);

        var active = data.ActiveRows;

        // 2. Path A — resolve Links.
        progress?.Report(new ProcessingProgress("Resolving links", 0, active.Count));
        var resolved = new Dictionary<MasterlistRow, ResolvedFile>();
        var needCrawl = new List<MasterlistRow>();
        int linkDone = 0;
        foreach (var row in active)
        {
            ct.ThrowIfCancellationRequested();
            ResolvedFile? rf = row.HasLink ? await _source.ResolveLinkAsync(row.Link!, ct) : null;
            if (rf is not null) resolved[row] = rf;
            else needCrawl.Add(row);
            progress?.Report(new ProcessingProgress("Resolving links", ++linkDone, active.Count));
        }

        // 3. Path B — crawl + match rows that still need a file.
        progress?.Report(new ProcessingProgress("Crawling document library", 0, 1));
        var crawled = new List<SourceFile>();
        await foreach (var f in _source.CrawlAsync(ct))
            crawled.Add(f);

        var report = _matcher.MatchCrawl(needCrawl, crawled);
        summary.UnmatchedFiles.AddRange(report.UnmatchedFiles.Select(f => f.Name));
        summary.ResolvedByLink = resolved.Count;
        summary.MatchedByCrawl = report.MatchedByCrawl;
        summary.NoFile = report.NoFile;
        summary.Ambiguous = report.Ambiguous;
        _logger?.LogInformation(
            "Matching completed. Resolved by link: {ResolvedByLink}, matched by crawl: {MatchedByCrawl}, no file: {NoFile}, ambiguous: {Ambiguous}, unmatched files: {UnmatchedFiles}.",
            summary.ResolvedByLink,
            summary.MatchedByCrawl,
            summary.NoFile,
            summary.Ambiguous,
            summary.UnmatchedFiles.Count);

        // 4. Build the work list of documents to process.
        var units = new List<WorkUnit>();
        foreach (var (row, rf) in resolved.Select(kv => (kv.Key, kv.Value)))
            units.Add(new WorkUnit(row, MatchStatus.ResolvedByLink,
                new List<FileRef> { new(rf.Name, ct2 => rf.OpenContent(ct2)) }));

        foreach (var dm in report.Documents)
        {
            if (dm.Row is null) continue; // matcher buckets every active row (no row-less entries)
            if (dm.Status == MatchStatus.MatchedByCrawl && dm.Files.Count > 0)
                units.Add(new WorkUnit(dm.Row, MatchStatus.MatchedByCrawl,
                    dm.Files.Select(f => new FileRef(f.Name, ct2 => _source.DownloadAsync(f, ct2))).ToList()));
            else // NoFile or Ambiguous -> unresolved; never asserts NO
            {
                var res = ResultBuilder.BuildUnresolved(dm.Row, dm.Status, ExtractionStatus.Empty);
                if (dm.Status == MatchStatus.Ambiguous)
                    res.Flags.Add(new LangFlag("AMBIGUOUS", dm.Note ?? string.Empty));
                summary.Documents.Add(res);
            }
        }

        // 5. Process units with bounded parallelism (download → extract → detect → discard).
        int total = units.Count, done = 0;
        var bag = new ConcurrentBag<DocumentResult>();
        await Parallel.ForEachAsync(units,
            new ParallelOptions { MaxDegreeOfParallelism = _maxParallelism, CancellationToken = ct },
            async (unit, token) =>
            {
                var result = await ProcessUnitAsync(unit, token);
                bag.Add(result);
                int n = Interlocked.Increment(ref done);
                progress?.Report(new ProcessingProgress("Processing documents", n, total, unit.Row.DocumentNumberRaw));
            });

        summary.Documents.AddRange(bag);
        _logger?.LogInformation(
            "Processing completed. Documents: {DocumentCount}, corrections: {CorrectionCount}, warnings: {WarningCount}.",
            summary.Documents.Count,
            summary.TrilingualCorrections,
            summary.Warnings.Count);
        return summary;
    }

    private async Task<DocumentResult> ProcessUnitAsync(WorkUnit unit, CancellationToken ct)
    {
        var parts = new List<LangResult>();
        foreach (var file in unit.Files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await using var content = await file.Open(ct);
                var extracted = _extractor.Extract(content, file.Name);
                parts.Add(_detector.Analyze(extracted.Text, extracted.Status));
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Failed to process file {FileName} for document {DocumentNumber}. Marking extraction as error.", file.Name, unit.Row.DocumentNumberRaw);
                parts.Add(_detector.Analyze(string.Empty, ExtractionStatus.Error));
            }
        }

        var agg = _detector.Aggregate(parts);
        return ResultBuilder.Build(unit.Row, agg, unit.Status, unit.Files.Select(f => f.Name));
    }

    private static async Task<MemoryStream> BufferAsync(Stream s, CancellationToken ct)
    {
        var ms = new MemoryStream();
        await s.CopyToAsync(ms, ct);
        ms.Position = 0;
        return ms;
    }

    private sealed record FileRef(string Name, Func<CancellationToken, Task<Stream>> Open);
    private sealed record WorkUnit(MasterlistRow Row, MatchStatus Status, List<FileRef> Files);
}
