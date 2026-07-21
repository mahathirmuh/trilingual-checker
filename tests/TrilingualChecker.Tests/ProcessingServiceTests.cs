using System.Runtime.CompilerServices;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using TrilingualChecker.Core.Detection;
using TrilingualChecker.Core.Export;
using TrilingualChecker.Core.Extraction;
using TrilingualChecker.Core.Matching;
using TrilingualChecker.Core.Models;
using TrilingualChecker.Core.Processing;
using TrilingualChecker.Core.SharePoint;
using Xunit;

namespace TrilingualChecker.Tests;

public class ProcessingServiceTests
{
    [Fact]
    public async Task EndToEnd_Hybrid_Resolve_Crawl_Detect_Recompute_Export()
    {
        var masterlist = MakeMasterlist();
        var trilingual = MakeTrilingualDocx();

        var source = new FakeSource(
            masterlist,
            filesById: new()
            {
                ["id_link1"] = trilingual,
                ["id_crawl17"] = trilingual,
            },
            crawl: new() { new SourceFile("MTI-OHS-SRT-FRM-017_Rev.000.docx", "id_crawl17") },
            links: new() { ["lnk1"] = ("MTI-HRM-DCC-FRM-001_Rev.000.docx", "id_link1") });

        var svc = new ProcessingService(source, new TextExtractor(), new LanguageDetector(), maxParallelism: 2);
        var summary = await svc.RunAsync();

        Assert.Equal(3, summary.ActiveCount);
        Assert.Equal(1, summary.ResolvedByLink);
        Assert.Equal(1, summary.MatchedByCrawl);
        Assert.Equal(1, summary.NoFile);

        var row2 = summary.Documents.Single(d => d.RowNumber == 2);
        Assert.Equal(MatchStatus.ResolvedByLink, row2.MatchStatus);
        Assert.Equal(ColumnState.Ok, row2.Indonesia.Final);
        Assert.Equal(TriState.Ok, row2.Trilingual);

        // Appendix-A row: was Trilingual=NO with all three columns OK -> corrected to OK.
        var row3 = summary.Documents.Single(d => d.RowNumber == 3);
        Assert.Equal(MatchStatus.MatchedByCrawl, row3.MatchStatus);
        Assert.Equal(TriState.Ok, row3.Trilingual);
        Assert.True(row3.TrilingualCorrected);
        Assert.True(summary.TrilingualCorrections >= 1);

        // No-file row is NeedsOcr/indeterminate, never NO.
        var row4 = summary.Documents.Single(d => d.RowNumber == 4);
        Assert.Equal(MatchStatus.NoFile, row4.MatchStatus);
        Assert.NotEqual(ColumnState.No, row4.Indonesia.Final);

        // Export: blank cells filled, Trilingual recomputed, original untouched.
        var outBytes = new ExcelExporter().Export(masterlist, summary.Documents);
        using var wb = new XLWorkbook(new MemoryStream(outBytes));
        var ws = wb.Worksheet("Documents");
        var cols = HeaderMap(ws);
        Assert.Equal("OK", ws.Cell(2, cols["INDONESIA"]).GetString()); // filled from detection
        Assert.Equal("OK", ws.Cell(3, cols["TRILINGUAL"]).GetString()); // corrected NO -> OK
        Assert.True(cols.ContainsKey("CONFLICT"));                       // helper column added

        // CSV report is produced with the audit header.
        var csv = CsvReporter.Write(summary.Documents);
        Assert.Contains("ExtractionStatus", csv);
        Assert.Contains("Trilingual_Corrected", csv);
    }

    private static Dictionary<string, int> HeaderMap(IXLWorksheet ws)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var header = ws.Row(1);
        int last = header.LastCellUsed()!.Address.ColumnNumber;
        for (int c = 1; c <= last; c++)
            map[header.Cell(c).GetString().Trim()] = c;
        return map;
    }

    private static byte[] MakeMasterlist()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Documents");
        string[] h = { "Document Number", "Title", "Status", "Link", "INDONESIA", "INGGRIS", "CHINA", "Trilingual" };
        for (int c = 0; c < h.Length; c++) ws.Cell(1, c + 1).Value = h[c];

        Row(ws, 2, "MTI-HRM-DCC-FRM-001_Rev.000", "t", "", "lnk1", "", "", "", "");
        Row(ws, 3, "MTI-OHS-SRT-FRM-017_Rev.000", "t", "", "", "OK", "OK", "OK", "NO"); // Appendix A
        Row(ws, 4, "MTI-XXX-YYY-ZZZ-999_Rev.000", "t", "", "", "", "", "", "");

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void Row(IXLWorksheet ws, int r, params string[] cells)
    {
        for (int c = 0; c < cells.Length; c++) ws.Cell(r, c + 1).Value = cells[c];
    }

    private static byte[] MakeTrilingualDocx()
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document(new Body());
            var b = main.Document.Body!;
            b.Append(new Paragraph(new Run(new Text(
                "Dokumen ini adalah laporan yang dibuat untuk perusahaan dan harus disetujui oleh manajer dalam rapat."))));
            b.Append(new Paragraph(new Run(new Text(
                "This document is the official report that must be approved by the manager and all the company staff."))));
            b.Append(new Table(new TableRow(new TableCell(new Paragraph(new Run(new Text(
                "公司财务报告必须由经理批准签字盖章生效")))))));
            main.Document.Save();
        }
        return ms.ToArray();
    }

    private sealed class FakeSource(
        byte[] masterlist,
        Dictionary<string, byte[]> filesById,
        List<SourceFile> crawl,
        Dictionary<string, (string name, string id)> links) : IDocumentSource
    {
        public Task<Stream> OpenMasterlistAsync(CancellationToken ct = default) =>
            Task.FromResult<Stream>(new MemoryStream(masterlist));

        public Task<ResolvedFile?> ResolveLinkAsync(string link, CancellationToken ct = default)
        {
            if (links.TryGetValue(link, out var v))
                return Task.FromResult<ResolvedFile?>(new ResolvedFile(v.name, v.id,
                    _ => Task.FromResult<Stream>(new MemoryStream(filesById[v.id]))));
            return Task.FromResult<ResolvedFile?>(null);
        }

        public async IAsyncEnumerable<SourceFile> CrawlAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            foreach (var f in crawl) yield return f;
            await Task.CompletedTask;
        }

        public Task<Stream> DownloadAsync(SourceFile file, CancellationToken ct = default) =>
            Task.FromResult<Stream>(new MemoryStream(filesById[file.Id]));
    }
}
