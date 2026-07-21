using TrilingualChecker.Core.Matching;
using Xunit;

namespace TrilingualChecker.Tests;

public class DocumentKeyTests
{
    [Theory]
    [InlineData("MTI-HRM-DCC-FRM-001_Rev.000", "MTI-HRM-DCC-FRM-001", "REV000")]
    [InlineData("MTI-HRM-DCC-FRM-003_Rev. 000", "MTI-HRM-DCC-FRM-003", "REV000")]
    [InlineData("MTI-OHS-SRT-FRM-089_Rev. 000", "MTI-OHS-SRT-FRM-089", "REV000")]
    [InlineData("MTI-HRM-DCC-FRM-001_A0", "MTI-HRM-DCC-FRM-001", "A0")]
    [InlineData("MTI-HRM-DCC-FRM-001", "MTI-HRM-DCC-FRM-001", "")]
    public void ParseColumn_CapturesBaseAndNormalizedVersion(string raw, string expectedBase, string expectedVer)
    {
        Assert.True(DocumentKey.TryParseColumn(raw, out var key));
        Assert.Equal(expectedBase, key!.Base);
        Assert.Equal(expectedVer, key.Version);
    }

    [Fact]
    public void VersionDistinguishesOtherwiseIdenticalNumbers()
    {
        DocumentKey.TryParseColumn("MTI-HRM-DCC-FRM-001_Rev.000", out var a);
        DocumentKey.TryParseColumn("MTI-HRM-DCC-FRM-001_A0", out var b);
        Assert.NotEqual(a!.Full, b!.Full);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void RevDotAndRevSpace_NormalizeEqual()
    {
        DocumentKey.TryParseColumn("MTI-HRM-DCC-FRM-001_Rev.000", out var a);
        DocumentKey.TryParseColumn("MTI-HRM-DCC-FRM-001_Rev. 000", out var b);
        Assert.Equal(a, b);
    }

    [Fact]
    public void LowercaseColumn_ParsesViaNormalization()
    {
        Assert.True(DocumentKey.TryParseColumn("mti-hrm-dcc-frm-001_rev.000", out var key));
        Assert.Equal("MTI-HRM-DCC-FRM-001", key!.Base);
    }

    [Fact]
    public void FourDigitNumber_IsRejected_NotTruncated()
    {
        // SPEC v2 §5.0 / finding match-5: must NOT silently capture "001" from "0017".
        Assert.False(DocumentKey.TryExtractFromName("MTI-HRM-DCC-FRM-0017_Rev.000.pdf", out _));
        Assert.False(DocumentKey.TryParseColumn("MTI-HRM-DCC-FRM-0017", out _));
    }

    [Fact]
    public void TwoDigitNumber_IsRejected()
    {
        Assert.False(DocumentKey.TryParseColumn("MTI-HRM-DCC-FRM-89", out _));
    }

    [Fact]
    public void Extract_RequiresTokenBoundary_NoSubstringMatch()
    {
        // finding match-4: a code glued to other alphanumerics must not match.
        Assert.False(DocumentKey.TryExtractFromName("GARBAGEMTI-HRM-DCC-FRM-001.pdf", out _));
        // but a clean boundary (space/start) does match.
        Assert.True(DocumentKey.TryExtractFromName("scan of MTI-HRM-DCC-FRM-001_Rev.000.pdf", out var key));
        Assert.Equal("MTI-HRM-DCC-FRM-001", key!.Base);
    }

    [Fact]
    public void Extract_StopsBeforeChnLanguageSuffix()
    {
        Assert.True(DocumentKey.TryExtractFromName("MTI-HRM-DCC-FRM-001_Rev.000_CHN.pdf", out var key));
        Assert.Equal("REV000", key!.Version); // _CHN not treated as version
        Assert.Equal("MTI-HRM-DCC-FRM-001_REV000", key.Full);
    }
}
