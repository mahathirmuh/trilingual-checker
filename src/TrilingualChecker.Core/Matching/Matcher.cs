using TrilingualChecker.Core.Models;

namespace TrilingualChecker.Core.Matching;

/// <summary>
/// File→row matcher (SPEC v2 §5). Path A (Link resolution) is handled by the orchestrator; this
/// class implements Path B: match crawled files to rows by version-aware key. Files are grouped by
/// full key FIRST (§5.3) so a base file and its _CHN sibling stay together and the tie-break runs
/// once per key-group (§5.4). Genuine collisions mark every candidate row Ambiguous — each active row
/// is bucketed exactly once so the §5.5 reconciliation (matched + nofile + ambiguous = active) holds.
/// </summary>
public sealed class Matcher
{
    /// <summary>Minimum Jaccard for a Title-similarity tie-break to be accepted.</summary>
    public double AcceptThreshold { get; init; } = 0.60;

    /// <summary>Minimum lead the top candidate must have over the runner-up; below this → Ambiguous.</summary>
    public double Margin { get; init; } = 0.15;

    public MatchReport MatchCrawl(IReadOnlyList<MasterlistRow> rows, IReadOnlyList<SourceFile> files)
    {
        var report = new MatchReport();

        // One DocumentMatch per row (default NoFile), indexed by full key (several rows may share a key).
        var byKey = new Dictionary<string, List<MasterlistRow>>(StringComparer.Ordinal);
        var matchByRow = new Dictionary<MasterlistRow, DocumentMatch>();
        foreach (var row in rows)
        {
            var dm = new DocumentMatch { Row = row, Status = MatchStatus.NoFile };
            report.Documents.Add(dm);
            matchByRow[row] = dm;
            if (row.Key is null) continue;
            if (!byKey.TryGetValue(row.Key.Full, out var list))
                byKey[row.Key.Full] = list = new List<MasterlistRow>();
            list.Add(row);
        }

        // Group files by extracted key (§5.3); files with no/unknown key are unmatched.
        var filesByKey = new Dictionary<string, List<SourceFile>>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (DocumentKey.TryExtractFromName(file.Name, out var key) && byKey.ContainsKey(key.Full))
            {
                if (!filesByKey.TryGetValue(key.Full, out var g))
                    filesByKey[key.Full] = g = new List<SourceFile>();
                g.Add(file);
            }
            else
            {
                report.UnmatchedFiles.Add(file);
            }
        }

        foreach (var (keyFull, group) in filesByKey.Select(kv => (kv.Key, kv.Value)))
        {
            var candidates = byKey[keyFull];

            MasterlistRow? chosen = candidates.Count == 1 ? candidates[0] : TieBreak(group, candidates);

            if (chosen is not null)
            {
                var dm = matchByRow[chosen];
                dm.Files.AddRange(group);
                dm.Status = MatchStatus.MatchedByCrawl;
            }
            else
            {
                // Inconclusive collision: mark EVERY candidate row Ambiguous (each counted once),
                // surface the candidates + the files for manual assignment. Do not guess (§5.4).
                var note = "Key maps to multiple active rows; title similarity inconclusive. Files: "
                           + string.Join(", ", group.Select(f => f.Name));
                foreach (var cand in candidates)
                {
                    var dm = matchByRow[cand];
                    dm.Status = MatchStatus.Ambiguous;
                    dm.Note = note;
                    dm.AmbiguousCandidates.Clear();
                    dm.AmbiguousCandidates.AddRange(candidates);
                }
            }
        }

        return report;
    }

    /// <summary>Tie-break a key-group as a unit: score each candidate by its best Title match across
    /// the group's file names. Returns null (→ Ambiguous) unless the top candidate clears the accept
    /// threshold and leads the runner-up by at least the margin.</summary>
    private MasterlistRow? TieBreak(List<SourceFile> group, List<MasterlistRow> candidates)
    {
        var ranked = candidates
            .Select(c => (row: c, score: group.Max(f => TitleSimilarity.Score(f.Name, c.Title, c.Key!))))
            .OrderByDescending(x => x.score)
            .ToList();

        if (ranked[0].score < AcceptThreshold) return null;
        if (ranked.Count > 1 && ranked[0].score - ranked[1].score < Margin) return null;
        return ranked[0].row;
    }
}
