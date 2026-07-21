using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using TrilingualChecker.Core.Detection;
using UglyToad.PdfPig;

namespace TrilingualChecker.Core.Extraction;

/// <summary>
/// Composite text extractor (SPEC v2 §6). Detects the real type from bytes, dispatches to the right
/// adapter, and maps "no usable text" to NeedsOcr/Empty rather than letting it become a false "NO".
/// All adapters run inside a try/catch so a corrupt/encrypted file becomes <see cref="ExtractionStatus.Error"/>.
/// </summary>
public sealed class TextExtractor : ITextExtractor
{
    public ExtractedText Extract(Stream content, string fileName)
    {
        byte[] data;
        using (var ms = new MemoryStream())
        {
            content.CopyTo(ms);
            data = ms.ToArray();
        }

        var type = FileTypeDetector.Detect(data, fileName);
        try
        {
            return type switch
            {
                FileType.Pdf => ExtractPdf(data),
                FileType.Docx => ExtractDocx(data),
                FileType.Xlsx => ExtractXlsx(data),
                FileType.LegacyXls => ExtractLegacyXls(data),
                FileType.LegacyDoc => ExtractLegacyDoc(data),
                _ => new ExtractedText(string.Empty, ExtractionStatus.Error),
            };
        }
        catch
        {
            // Encrypted / corrupt / unsupported variant — flag and continue (SPEC §9).
            return new ExtractedText(string.Empty, ExtractionStatus.Error);
        }
    }

    private static ExtractedText ExtractPdf(byte[] data)
    {
        var sb = new StringBuilder();
        using (var doc = PdfDocument.Open(data))
        {
            foreach (var page in doc.GetPages())
                sb.AppendLine(page.Text);
        }
        var text = sb.ToString();
        // PdfPig returns (near-)empty for scanned pages with no text layer => needs OCR (SPEC §6/§9).
        return new ExtractedText(text, HasLetters(text) ? ExtractionStatus.Ok : ExtractionStatus.NeedsOcr);
    }

    private static ExtractedText ExtractDocx(byte[] data)
    {
        var sb = new StringBuilder();
        using (var ms = new MemoryStream(data, writable: false))
        using (var doc = WordprocessingDocument.Open(ms, false))
        {
            var main = doc.MainDocumentPart;
            if (main is not null)
            {
                // Body covers paragraphs, tables and NESTED tables; AppendAllText also picks up DrawingML
                // (shape/SmartArt/text-box a:t). Then headers, footers, footnotes, endnotes and comments —
                // non-Indonesian content often lives in exactly these places (SPEC v2 §6).
                if (main.Document?.Body is { } body) AppendAllText(body, sb);
                foreach (var hp in main.HeaderParts) AppendAllText(hp.Header, sb);
                foreach (var fp in main.FooterParts) AppendAllText(fp.Footer, sb);
                if (main.FootnotesPart?.Footnotes is { } fn) AppendAllText(fn, sb);
                if (main.EndnotesPart?.Endnotes is { } en) AppendAllText(en, sb);
                if (main.WordprocessingCommentsPart?.Comments is { } cm) AppendAllText(cm, sb);
            }
        }
        var text = sb.ToString();
        return new ExtractedText(text, HasLetters(text) ? ExtractionStatus.Ok : ExtractionStatus.Empty);
    }

    private static void AppendAllText(DocumentFormat.OpenXml.OpenXmlElement? root, StringBuilder sb)
    {
        if (root is null) return;
        foreach (var t in root.Descendants<Text>())
            sb.Append(t.Text);
        // DrawingML text (text boxes, SmartArt, shapes) is a different element type (a:t).
        foreach (var t in root.Descendants<DocumentFormat.OpenXml.Drawing.Text>())
            sb.Append(t.Text);
        sb.AppendLine();
    }

    private static ExtractedText ExtractXlsx(byte[] data)
    {
        var sb = new StringBuilder();
        using (var ms = new MemoryStream(data, writable: false))
        using (var wb = new XLWorkbook(ms))
        {
            foreach (var ws in wb.Worksheets)
                foreach (var cell in ws.CellsUsed())
                {
                    var v = cell.GetString();
                    if (!string.IsNullOrWhiteSpace(v)) sb.AppendLine(v);
                }
        }
        var text = sb.ToString();
        return new ExtractedText(text, HasLetters(text) ? ExtractionStatus.Ok : ExtractionStatus.Empty);
    }

    private static ExtractedText ExtractLegacyXls(byte[] data)
    {
        var sb = new StringBuilder();
        using (var ms = new MemoryStream(data, writable: false))
        using (var wb = new HSSFWorkbook(ms))
        {
            for (int i = 0; i < wb.NumberOfSheets; i++)
            {
                var sheet = wb.GetSheetAt(i);
                foreach (IRow row in sheet)
                {
                    foreach (var cell in row.Cells)
                    {
                        sb.Append(SafeCell(cell));
                        sb.Append(' ');
                    }
                    sb.AppendLine();
                }
            }
        }
        var text = sb.ToString();
        return new ExtractedText(text, HasLetters(text) ? ExtractionStatus.Ok : ExtractionStatus.Empty);
    }

    private static string SafeCell(ICell cell)
    {
        try
        {
            return cell.CellType == CellType.Numeric ? cell.NumericCellValue.ToString() : cell.ToString() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>Legacy binary .doc. NPOI 2.7.0 does not ship an in-process HWPF reader, so this is
    /// flagged as Error (never a false "NO") and is expected to be handled by the optional LibreOffice
    /// headless conversion step (SPEC v2 §2/§9). Kept as a distinct branch so the pipeline can route it.</summary>
    private static ExtractedText ExtractLegacyDoc(byte[] data) =>
        new(string.Empty, ExtractionStatus.Error);

    private static bool HasLetters(string s)
    {
        foreach (var r in s.EnumerateRunes())
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(r.Value) is
                System.Globalization.UnicodeCategory.UppercaseLetter or
                System.Globalization.UnicodeCategory.LowercaseLetter or
                System.Globalization.UnicodeCategory.OtherLetter or
                System.Globalization.UnicodeCategory.TitlecaseLetter or
                System.Globalization.UnicodeCategory.ModifierLetter)
                return true;
        return false;
    }
}
