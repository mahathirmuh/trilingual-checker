using ClosedXML.Excel;
using TrilingualChecker.Core.Masterlist;
using TrilingualChecker.Core.Models;
using Xunit;

namespace TrilingualChecker.Tests;

public class MasterlistLoaderTests
{
    [Fact]
    public void Load_CountsActiveAndUnique_NormalizesValues_Warns()
    {
        var data = new MasterlistLoader().Load(new MemoryStream(MakeMasterlist()));

        // rows 2,4,5 active; row 3 superseded
        Assert.Equal(3, data.ActiveCount);
        // active rows with a parseable key: rows 2 and 4 -> 2 distinct base numbers (row 5 unparseable)
        Assert.Equal(2, data.UniqueBaseCount);
        Assert.Equal(1, data.UnparseableActiveKeys);

        var row4 = data.AllRows.Single(r => r.RowNumber == 4);
        Assert.Equal(LangValue.No, row4.China);     // "ON" typo normalized to NO
        Assert.False(row4.HasLink);

        var row2 = data.AllRows.Single(r => r.RowNumber == 2);
        Assert.True(row2.HasLink);
        Assert.Equal("MTI-HRM-DCC-FRM-001", row2.Key!.Base);

        Assert.Contains(data.Warnings, w => w.Contains("ON"));
        Assert.Contains(data.Warnings, w => w.Contains("NOT-A-DOCNUM"));
    }

    private static byte[] MakeMasterlist()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Documents");
        string[] headers = { "Document Number", "Title", "Status", "Link", "INDONESIA", "INGGRIS", "CHINA", "Trilingual" };
        for (int c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];

        AddRow(ws, 2, "MTI-HRM-DCC-FRM-001_Rev.000", "MTI-HRM-DCC-FRM-001 - Judul", "", "https://sp/abc", "OK", "OK", "OK", "OK");
        AddRow(ws, 3, "MTI-HRM-DCC-FRM-002_Rev.000", "t", "Superseded", "", "OK", "NO", "", "");
        AddRow(ws, 4, "MTI-OHS-SRT-FRM-089_Rev. 000", "t", "", "", "NO", "OK", "ON", "OK");
        AddRow(ws, 5, "NOT-A-DOCNUM", "t", "", "", "", "", "", "");

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void AddRow(IXLWorksheet ws, int r, params string[] cells)
    {
        for (int c = 0; c < cells.Length; c++)
            ws.Cell(r, c + 1).Value = cells[c];
    }
}
