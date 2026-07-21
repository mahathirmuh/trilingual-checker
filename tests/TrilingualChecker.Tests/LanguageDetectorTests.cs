using TrilingualChecker.Core.Detection;
using Xunit;

namespace TrilingualChecker.Tests;

public class LanguageDetectorTests
{
    private readonly LanguageDetector _d = new(); // default: no NTextCat refiner

    private const string IdText =
        "Dokumen ini adalah laporan keuangan yang dibuat oleh tim untuk perusahaan " +
        "dan harus disetujui oleh manajer dalam rapat tahunan tersebut.";
    private const string EnText =
        "This document is the financial report that must be approved by the manager " +
        "and all of the staff during the annual meeting of the company.";
    private const string ZhText = "公司财务报告必须由经理批准"; // 13 Han runes
    // Short English (~48 letters) so a couple of stray Han push zh share above 2%,
    // letting the MinHanRunes guard be exercised rather than masked by a long denominator.
    private const string ShortEn = "This is the report of the company and the staff approved it.";

    [Fact]
    public void PureIndonesian_PresentIdOnly()
    {
        var r = _d.Analyze(IdText);
        var p = r.Present();
        Assert.True(r.HasEvidence);
        Assert.True(p["id"]);
        Assert.False(p["en"]);
        Assert.False(p["zh"]);
    }

    [Fact]
    public void PureEnglish_PresentEnOnly()
    {
        var r = _d.Analyze(EnText);
        var p = r.Present();
        Assert.True(r.HasEvidence);
        Assert.False(p["id"]);
        Assert.True(p["en"]);
        Assert.False(p["zh"]);
    }

    [Fact]
    public void PureChinese_PresentZhOnly()
    {
        var r = _d.Analyze(ZhText);
        var p = r.Present();
        Assert.True(p["zh"]);
        Assert.False(p["id"]);
        Assert.False(p["en"]);
        Assert.Equal(13, r.Counts["zh"]);
        Assert.Equal(0, r.Segments); // Han stripped -> no Latin segments
    }

    [Fact]
    public void MixedIdEn_InOneDocument_BothPresent()
    {
        var r = _d.Analyze(IdText + "\n" + EnText);
        var p = r.Present();
        Assert.True(p["id"]);
        Assert.True(p["en"]);
        Assert.False(p["zh"]);
    }

    [Fact]
    public void MixedIdZh_BothPresent()
    {
        var r = _d.Analyze(IdText + " " + ZhText);
        var p = r.Present();
        Assert.True(p["id"]);
        Assert.True(p["zh"]);
        Assert.False(p["en"]);
    }

    [Fact]
    public void AggregateThreeFiles_IsTrilingual()
    {
        var agg = _d.Aggregate(new[]
        {
            _d.Analyze(IdText),
            _d.Analyze(EnText),
            _d.Analyze(ZhText),
        });
        Assert.True(agg.HasEvidence);
        Assert.True(agg.IsTrilingual());
        Assert.Equal(ExtractionStatus.Ok, agg.Status);
    }

    // --- Safety: empty / scanned extraction must NOT become NO/NO/NO -----------------------

    [Fact]
    public void EmptyText_IsEmptyStatus_NotEvidence_NotPresent()
    {
        var r = _d.Analyze("");
        Assert.Equal(ExtractionStatus.Empty, r.Status);
        Assert.False(r.HasEvidence);
        Assert.Equal(0, r.TotalLetters);
        var p = r.Present();
        Assert.False(p["id"]);
        Assert.False(p["en"]);
        Assert.False(p["zh"]);
    }

    [Fact]
    public void DigitPunctuationOnly_IsEmptyStatus()
    {
        var r = _d.Analyze("123 !!! 456.789 ---");
        Assert.Equal(ExtractionStatus.Empty, r.Status);
        Assert.False(r.HasEvidence);
    }

    [Fact]
    public void ScannedPdf_NeedsOcrStatus_Preserved_AndNotEvidence()
    {
        var r = _d.Analyze("", ExtractionStatus.NeedsOcr);
        Assert.Equal(ExtractionStatus.NeedsOcr, r.Status);
        Assert.False(r.HasEvidence);
    }

    [Fact]
    public void Aggregate_PropagatesWorstStatus_AndFlagsNeedsOcr()
    {
        var agg = _d.Aggregate(new[]
        {
            _d.Analyze(IdText),                          // Ok
            _d.Analyze("", ExtractionStatus.NeedsOcr),   // scanned
        });
        Assert.Equal(ExtractionStatus.NeedsOcr, agg.Status);
        Assert.False(agg.HasEvidence); // not Ok -> must not assert NO
        Assert.Contains(agg.Flags, f => f.Type == "NEEDS_OCR");
    }

    // --- Threshold sensitivity guards ------------------------------------------------------

    [Fact]
    public void TwoStrayHan_InLatinDoc_DoesNotFlipZhPresent()
    {
        // ~48 Latin letters + exactly 2 Han ("公司"): zh share > 2% but < MinHanRunes.
        var text = ShortEn + " 公司";
        var r = _d.Analyze(text);
        Assert.Equal(2, r.Counts["zh"]);
        Assert.True(r.Shares()["zh"] >= 0.02);     // share alone would say present
        Assert.False(r.Present()["zh"]);            // guard keeps it absent
    }

    [Fact]
    public void ThreeHan_InLatinDoc_IsZhPresent()
    {
        var text = ShortEn + " 公司部"; // 3 Han
        var r = _d.Analyze(text);
        Assert.Equal(3, r.Counts["zh"]);
        Assert.True(r.Present()["zh"]);
    }

    // --- Known limitation: function-word-free titles go to 'unknown' (SPEC v2 §7.5) --------

    [Fact]
    public void TitleWithoutFunctionWords_FallsToUnknown_WithoutRefiner()
    {
        var r = _d.Analyze("Laporan Keuangan Tahunan Manajemen Proyek Konstruksi");
        Assert.True(r.Counts["unknown"] > 0);
        Assert.Equal(0, r.Counts["id"]);
        Assert.Equal(0, r.Counts["en"]);
    }

    [Fact]
    public void Refiner_RescuesUnknownTitle()
    {
        var d = new LanguageDetector(new FakeRefiner("id"));
        Assert.Equal("id", d.ClassifyLatin("Laporan Keuangan Tahunan"));
    }

    // --- Rounding: 'en' must be rounded, not truncated (v1 bug algo-3) ----------------------

    [Fact]
    public void MixedOddLetterSegment_RoundsEn_NotTruncate()
    {
        // "di the": id={di}, en={the} -> mixed; 5 letters -> idC=enC=2.5.
        // Truncation (v1) would give en=2; correct rounding gives en=3.
        var r = _d.Analyze("di the");
        Assert.Equal(3, r.Counts["en"]);
        Assert.Equal(3, r.Counts["id"]);
    }

    // --- Han counting / stripping symmetry incl. supplementary plane (Ext B) ---------------

    [Fact]
    public void CountHan_CountsSupplementaryExtB_AsOneRune()
    {
        var extB = char.ConvertFromUtf32(0x20000); // CJK Ext B, 2 UTF-16 units
        Assert.Equal(2, extB.Length);
        Assert.Equal(1, LanguageDetector.CountHan(extB));
    }

    [Fact]
    public void StripHan_RemovesExtB_Symmetrically()
    {
        var s = "A" + char.ConvertFromUtf32(0x20000) + "B一C"; // includes BMP + Ext B Han
        var stripped = LanguageDetector.StripHan(s);
        Assert.Equal(0, LanguageDetector.CountHan(stripped)); // nothing Han remains
        Assert.Contains("A", stripped);
        Assert.Contains("B", stripped);
        Assert.Contains("C", stripped);
    }

    private sealed class FakeRefiner(string verdict) : ILatinRefiner
    {
        public string? Refine(string segment) => verdict;
    }
}
