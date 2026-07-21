using TrilingualChecker.Core.Detection;
using TrilingualChecker.Core.Models;
using TrilingualChecker.Core.Matching;
using TrilingualChecker.Core.Processing;
using Xunit;

namespace TrilingualChecker.Tests;

public class TrilingualRuleTests
{
    private static ColumnState S(string v) => v switch { "OK" => ColumnState.Ok, "NO" => ColumnState.No, _ => ColumnState.Unknown };

    // SPEC v2 Lampiran A — all 11 rows must be corrected by recomputing Trilingual from the 3 columns.
    public static readonly TheoryData<string, string, string, string, string> AppendixA = new()
    {
        // docNum,                         oldTri, id, en, cn
        { "MTI-HRM-DCC-FRM-001_Rev.000",   "OK", "NO", "OK", "NO" },
        { "MTI-HRM-DCC-FRM-003_Rev.000",   "OK", "NO", "OK", "NO" },
        { "MTI-OHS-SRT-FRM-089_Rev.000",   "OK", "NO", "OK", "OK" },
        { "MTI-OHS-SRT-FRM-017_Rev.000",   "NO", "OK", "OK", "OK" },
        { "MTI-OHS-SRT-FRM-018_Rev.000",   "NO", "OK", "OK", "OK" },
        { "MTI-OHS-TRA-FRM-001_Rev.000",   "NO", "OK", "OK", "OK" },
        { "MTI-OHS-TRA-FRM-005_Rev.000",   "NO", "OK", "OK", "OK" },
        { "MTI-OHS-TRA-FRM-010_Rev.000",   "NO", "OK", "OK", "OK" },
        { "MTI-OHS-OIH-FRM-013_Rev.000",   "NO", "OK", "OK", "OK" },
        { "MTI-OHS-OIH-FRM-014_Rev.000",   "NO", "OK", "OK", "OK" },
        { "MTI-OHS-OIH-FRM-019_Rev.000",   "NO", "OK", "OK", "OK" },
    };

    [Theory]
    [MemberData(nameof(AppendixA))]
    public void AppendixA_RowsAreCorrected_ByRecompute(string docNum, string oldTri, string id, string en, string cn)
    {
        var recomputed = TrilingualRule.From(S(id), S(en), S(cn));
        var expected = id == "OK" && en == "OK" && cn == "OK" ? TriState.Ok : TriState.No;
        Assert.Equal(expected, recomputed);

        // The whole point of Appendix A: the old flag was wrong, so recompute must DIFFER from it.
        bool oldOk = oldTri == "OK";
        bool newOk = recomputed == TriState.Ok;
        Assert.True(oldOk != newOk, $"Appendix A row should change after recompute: {docNum}");
    }

    [Fact]
    public void Recompute_Indeterminate_WhenAnyColumnNotDeterminate()
    {
        Assert.Equal(TriState.Indeterminate, TrilingualRule.From(ColumnState.Ok, ColumnState.NeedsOcr, ColumnState.Ok));
        Assert.Equal(TriState.Indeterminate, TrilingualRule.From(ColumnState.Ok, ColumnState.Unknown, ColumnState.Ok));
    }

    // --- ResultBuilder tri-valued mapping (SPEC v2 §8.1) ----------------------------------

    private static MasterlistRow RowWith(LangValue id, LangValue en, LangValue zh, string oldTri = "")
    {
        DocumentKey.TryParseColumn("MTI-HRM-DCC-FRM-001_Rev.000", out var key);
        return new MasterlistRow
        {
            RowNumber = 2,
            DocumentNumberRaw = "MTI-HRM-DCC-FRM-001_Rev.000",
            IsActive = true,
            Indonesia = id,
            Inggris = en,
            China = zh,
            TrilingualRaw = oldTri,
            Key = key,
        };
    }

    private static LangResult Trilingual()
    {
        var d = new LanguageDetector();
        return d.Aggregate(new[]
        {
            d.Analyze("Dokumen ini adalah laporan yang dibuat untuk perusahaan dan harus disetujui oleh manajer rapat."),
            d.Analyze("This document is the report that must be approved by the manager and all the company staff."),
            d.Analyze("公司财务报告必须由经理批准签字"),
        });
    }

    [Fact]
    public void BlankColumns_AreFilledFromDetection_NoConflict()
    {
        var r = ResultBuilder.Build(RowWith(LangValue.Blank, LangValue.Blank, LangValue.Blank), Trilingual(),
            MatchStatus.MatchedByCrawl, new[] { "f.docx" });

        Assert.Equal(ColumnState.Ok, r.Indonesia.Final);
        Assert.Equal(ColumnState.Ok, r.Inggris.Final);
        Assert.Equal(ColumnState.Ok, r.China.Final);
        Assert.False(r.HasConflict);
        Assert.Equal(TriState.Ok, r.Trilingual);
    }

    [Fact]
    public void ExistingValue_NotOverwritten_ConflictSurfaced()
    {
        // Masterlist says Indonesia=NO, but the document clearly contains Indonesian.
        var r = ResultBuilder.Build(RowWith(LangValue.No, LangValue.Ok, LangValue.Ok), Trilingual(),
            MatchStatus.MatchedByCrawl, new[] { "f.docx" });

        Assert.True(r.Indonesia.Conflict);
        Assert.Equal(ColumnState.No, r.Indonesia.Final);        // old value kept, not overwritten
        Assert.Equal(ColumnState.Ok, r.Indonesia.AutoSuggestion); // proposal recorded for review
    }

    [Fact]
    public void NoEvidence_NeverWritesNo()
    {
        var d = new LanguageDetector();
        var agg = d.Aggregate(new[] { d.Analyze("", ExtractionStatus.NeedsOcr) });
        var r = ResultBuilder.Build(RowWith(LangValue.Blank, LangValue.Blank, LangValue.Blank), agg,
            MatchStatus.MatchedByCrawl, new[] { "scan.pdf" });

        Assert.Equal(ColumnState.NeedsOcr, r.Indonesia.Detected);
        Assert.NotEqual(ColumnState.No, r.Indonesia.Final);
        Assert.Equal(TriState.Indeterminate, r.Trilingual);
    }
}
