using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using TrilingualChecker.Core.Detection;
using TrilingualChecker.Core.Extraction;
using Xunit;

namespace TrilingualChecker.Tests;

public class ExtractionTests
{
    private readonly TextExtractor _x = new();

    [Fact]
    public void Detect_PdfMagic()
    {
        var data = "%PDF-1.7\nsome stuff"u8.ToArray();
        Assert.Equal(FileType.Pdf, FileTypeDetector.Detect(data, "whatever.bin"));
    }

    [Fact]
    public void Detect_Ole2Magic_AsLegacyByExtension()
    {
        var data = new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0 };
        Assert.Equal(FileType.LegacyXls, FileTypeDetector.Detect(data, "old.xls"));
        Assert.Equal(FileType.LegacyDoc, FileTypeDetector.Detect(data, "old.doc"));
    }

    [Fact]
    public void Detect_Docx_FromZipContent_EvenWithWrongExtension()
    {
        var data = MakeDocx("hello", "hdr", "cell");
        // Extension lies (.bin) but content inspection must still identify docx.
        Assert.Equal(FileType.Docx, FileTypeDetector.Detect(data, "mislabeled.bin"));
    }

    [Fact]
    public void Detect_Xlsx_FromZipContent()
    {
        var data = MakeXlsx("anything");
        Assert.Equal(FileType.Xlsx, FileTypeDetector.Detect(data, "book.xlsx"));
    }

    [Fact]
    public void Docx_Extraction_IncludesBody_Header_AndTableText()
    {
        var data = MakeDocx(
            body: "Dokumen badan utama",
            header: "Header berisi 中文 部门",
            tableCell: "Sel tabel English content");
        var r = _x.Extract(new MemoryStream(data), "file.docx");

        Assert.Equal(ExtractionStatus.Ok, r.Status);
        Assert.Contains("badan utama", r.Text);
        Assert.Contains("Sel tabel", r.Text);   // table cell captured
        Assert.Contains("中文", r.Text);          // header captured (key robustness point)
    }

    [Fact]
    public void Xlsx_Extraction_LinearizesCells()
    {
        var data = MakeXlsx("Laporan Keuangan", "Annual Report", "财务报告");
        var r = _x.Extract(new MemoryStream(data), "book.xlsx");

        Assert.Equal(ExtractionStatus.Ok, r.Status);
        Assert.Contains("Laporan", r.Text);
        Assert.Contains("Annual", r.Text);
        Assert.Contains("财务", r.Text);
    }

    [Fact]
    public void Docx_Then_DetectorEndToEnd_IsTrilingual()
    {
        var data = MakeDocx(
            body: "Dokumen ini adalah laporan yang dibuat untuk perusahaan dan harus disetujui oleh manajer.",
            header: "This document is the official report approved by the manager and all staff members.",
            tableCell: "公司财务报告必须由经理批准签字盖章");
        var r = _x.Extract(new MemoryStream(data), "file.docx");
        var detector = new LanguageDetector();
        var result = detector.Analyze(r.Text, r.Status);

        Assert.True(result.IsTrilingual());
    }

    [Fact]
    public void GarbageBytes_AreUnknown_AndExtractError()
    {
        var data = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        Assert.Equal(FileType.Unknown, FileTypeDetector.Detect(data, "mystery.dat"));
        var r = _x.Extract(new MemoryStream(data), "mystery.dat");
        Assert.Equal(ExtractionStatus.Error, r.Status); // never silently "no language"
    }

    // --- helpers: build real OOXML files in-memory ----------------------------------------

    private static byte[] MakeDocx(string body, string header, string tableCell)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document(new Body());
            var b = main.Document.Body!;
            b.Append(new Paragraph(new Run(new Text(body))));

            var table = new Table(new TableRow(new TableCell(new Paragraph(new Run(new Text(tableCell))))));
            b.Append(table);

            var hp = main.AddNewPart<HeaderPart>();
            hp.Header = new Header(new Paragraph(new Run(new Text(header))));
            var hid = main.GetIdOfPart(hp);
            b.Append(new SectionProperties(new HeaderReference { Type = HeaderFooterValues.Default, Id = hid }));

            main.Document.Save();
        }
        return ms.ToArray();
    }

    private static byte[] MakeXlsx(params string[] cells)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Sheet1");
        for (int i = 0; i < cells.Length; i++)
            ws.Cell(i + 1, 1).Value = cells[i];
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
