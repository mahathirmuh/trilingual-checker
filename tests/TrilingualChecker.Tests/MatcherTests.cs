using TrilingualChecker.Core.Matching;
using TrilingualChecker.Core.Models;
using Xunit;

namespace TrilingualChecker.Tests;

public class MatcherTests
{
    private static MasterlistRow Row(int n, string docNum, string title = "")
    {
        DocumentKey.TryParseColumn(docNum, out var key);
        return new MasterlistRow
        {
            RowNumber = n,
            DocumentNumberRaw = docNum,
            Title = title.Length == 0 ? docNum + " - Untitled" : title,
            IsActive = true,
            Key = key,
        };
    }

    [Fact]
    public void VersionAwareKey_RoutesFilesToCorrectRevisionRow()
    {
        var rows = new[]
        {
            Row(2, "MTI-HRM-DCC-FRM-001_Rev.000"),
            Row(3, "MTI-HRM-DCC-FRM-001_A0"),
        };
        var files = new[]
        {
            new SourceFile("MTI-HRM-DCC-FRM-001_Rev.000.pdf", "f1"),
            new SourceFile("MTI-HRM-DCC-FRM-001_A0.pdf", "f2"),
        };

        var report = new Matcher().MatchCrawl(rows, files);

        Assert.Empty(report.UnmatchedFiles);
        Assert.Equal(0, report.Ambiguous);
        Assert.Equal(2, report.MatchedByCrawl);
        var rev = report.Documents.Single(d => d.Row?.RowNumber == 2);
        Assert.Single(rev.Files);
        Assert.Equal("f1", rev.Files[0].Id);
    }

    [Fact]
    public void MultipleFilesPerDocument_Grouped_IncludingChn()
    {
        var rows = new[] { Row(2, "MTI-HRM-DCC-FRM-001_Rev.000") };
        var files = new[]
        {
            new SourceFile("MTI-HRM-DCC-FRM-001_Rev.000.pdf", "main"),
            new SourceFile("MTI-HRM-DCC-FRM-001_Rev.000_CHN.pdf", "chn"),
        };

        var report = new Matcher().MatchCrawl(rows, files);

        var doc = Assert.Single(report.Documents);
        Assert.Equal(MatchStatus.MatchedByCrawl, doc.Status);
        Assert.Equal(2, doc.Files.Count);
    }

    [Fact]
    public void NoFileForRow_IsReportedAsNoFile()
    {
        var rows = new[] { Row(2, "MTI-HRM-DCC-FRM-001_Rev.000") };
        var report = new Matcher().MatchCrawl(rows, Array.Empty<SourceFile>());
        Assert.Equal(1, report.NoFile);
        Assert.Equal(MatchStatus.NoFile, report.Documents[0].Status);
    }

    [Fact]
    public void UnmatchedFile_IsReported()
    {
        var rows = new[] { Row(2, "MTI-HRM-DCC-FRM-001_Rev.000") };
        var files = new[] { new SourceFile("MTI-ZZZ-ZZZ-ZZZ-999_Rev.000.pdf", "x") };
        var report = new Matcher().MatchCrawl(rows, files);
        Assert.Single(report.UnmatchedFiles);
        Assert.Equal(1, report.NoFile); // the row still has no file
    }

    [Fact]
    public void SameKeyTwoRows_DissimilarTitles_BothRowsAmbiguous_ReconciliationHolds()
    {
        // Two active rows truly share base+version; filename doesn't favor either title.
        var rows = new[]
        {
            Row(2, "MTI-HRM-DCC-FRM-001_Rev.000", "MTI-HRM-DCC-FRM-001 - Kebijakan Cuti Karyawan"),
            Row(3, "MTI-HRM-DCC-FRM-001_Rev.000", "MTI-HRM-DCC-FRM-001 - Prosedur Lembur Produksi"),
        };
        var files = new[] { new SourceFile("MTI-HRM-DCC-FRM-001_Rev.000.pdf", "f1") };

        var report = new Matcher().MatchCrawl(rows, files);

        // Each candidate row is bucketed once as Ambiguous (no double-count, no row-less entry).
        Assert.Equal(2, report.Ambiguous);
        Assert.All(report.Documents, d => Assert.Equal(MatchStatus.Ambiguous, d.Status));
        Assert.All(report.Documents, d => Assert.Equal(2, d.AmbiguousCandidates.Count));
        Assert.Empty(report.UnmatchedFiles);
        // §5.5 self-check: matched + nofile + ambiguous == active rows.
        Assert.Equal(rows.Length, report.MatchedByCrawl + report.NoFile + report.Ambiguous);
    }

    [Fact]
    public void SameKeyTwoRows_TitleSimilarityBreaksTie()
    {
        var rows = new[]
        {
            Row(2, "MTI-HRM-DCC-FRM-001_Rev.000", "MTI-HRM-DCC-FRM-001 - Kebijakan Cuti Karyawan Tahunan"),
            Row(3, "MTI-HRM-DCC-FRM-001_Rev.000", "MTI-HRM-DCC-FRM-001 - Prosedur Lembur Produksi Pabrik"),
        };
        // Filename clearly echoes row 2's title tokens.
        var files = new[] { new SourceFile("MTI-HRM-DCC-FRM-001_Rev.000 Kebijakan Cuti Karyawan Tahunan.pdf", "f1") };

        var report = new Matcher().MatchCrawl(rows, files);

        Assert.Equal(0, report.Ambiguous);
        var matched = report.Documents.Single(d => d.Status == MatchStatus.MatchedByCrawl);
        Assert.Equal(2, matched.Row!.RowNumber);
        Assert.Equal(rows.Length, report.MatchedByCrawl + report.NoFile + report.Ambiguous);
    }

    [Fact]
    public void ChnSibling_GroupedWithChosenRow_NotSplit_WhenTwoCandidates()
    {
        // Two rows share the key; the base file echoes row 2's title, and a _CHN sibling has no title
        // signal. Files must be grouped by key and BOTH attached to the chosen row (not split).
        var rows = new[]
        {
            Row(2, "MTI-HRM-DCC-FRM-001_Rev.000", "MTI-HRM-DCC-FRM-001 - Kebijakan Cuti Karyawan Tahunan"),
            Row(3, "MTI-HRM-DCC-FRM-001_Rev.000", "MTI-HRM-DCC-FRM-001 - Prosedur Lembur Produksi Pabrik"),
        };
        var files = new[]
        {
            new SourceFile("MTI-HRM-DCC-FRM-001_Rev.000 Kebijakan Cuti Karyawan Tahunan.pdf", "base"),
            new SourceFile("MTI-HRM-DCC-FRM-001_Rev.000_CHN.pdf", "chn"),
        };

        var report = new Matcher().MatchCrawl(rows, files);

        var matched = report.Documents.Single(d => d.Status == MatchStatus.MatchedByCrawl);
        Assert.Equal(2, matched.Row!.RowNumber);
        Assert.Equal(2, matched.Files.Count); // base + _CHN grouped together
        Assert.Equal(rows.Length, report.MatchedByCrawl + report.NoFile + report.Ambiguous);
    }
}
