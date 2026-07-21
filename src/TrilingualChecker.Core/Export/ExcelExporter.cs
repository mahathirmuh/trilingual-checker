using ClosedXML.Excel;
using TrilingualChecker.Core.Models;
using TrilingualChecker.Core.Processing;

namespace TrilingualChecker.Core.Export;

/// <summary>
/// Produces "Masterlist - Auto-filled.xlsx" from a copy of the original workbook (SPEC v2 §8).
/// - Fills only BLANK language cells; never overwrites an existing value.
/// - On disagreement writes the proposal to *_AUTO + CONFLICT=Y for the reviewer.
/// - Recomputes Trilingual purely from the final column states; leaves it blank when indeterminate.
/// Note (§8.4): ClosedXML does not round-trip PivotTables/charts — the SUMMARY sheet must be rebuilt
/// separately; this writer does not touch it. The original SharePoint file is never modified.
/// </summary>
public sealed class ExcelExporter
{
    public byte[] Export(byte[] originalXlsx, IReadOnlyList<DocumentResult> results, string sheet = "Documents")
    {
        using var wb = new XLWorkbook(new MemoryStream(originalXlsx));
        var ws = wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name, sheet, StringComparison.OrdinalIgnoreCase))
                 ?? wb.Worksheet(1);

        var header = ws.Row(1);
        var cols = MapHeaders(header);

        int cId = Find(cols, "INDONESIA");
        int cEn = Find(cols, "INGGRIS");
        int cZh = Find(cols, "CHINA");
        int cTri = Find(cols, "TRILINGUAL");

        // Append helper columns (idempotent: reuse if already present).
        int cIdAuto = EnsureColumn(ws, header, cols, "INDONESIA_AUTO");
        int cEnAuto = EnsureColumn(ws, header, cols, "INGGRIS_AUTO");
        int cZhAuto = EnsureColumn(ws, header, cols, "CHINA_AUTO");
        int cConflict = EnsureColumn(ws, header, cols, "CONFLICT");
        int cExtract = EnsureColumn(ws, header, cols, "EXTRACTION_STATUS");

        foreach (var r in results)
        {
            if (r.RowNumber <= 1) continue;
            var row = ws.Row(r.RowNumber);

            WriteColumn(row, cId, cIdAuto, r.Indonesia);
            WriteColumn(row, cEn, cEnAuto, r.Inggris);
            WriteColumn(row, cZh, cZhAuto, r.China);

            if (cConflict > 0) row.Cell(cConflict).Value = r.HasConflict ? "Y" : "N";
            if (cExtract > 0) row.Cell(cExtract).Value = r.Extraction.ToString();

            if (cTri > 0)
            {
                // Recompute purely from finals; leave blank when indeterminate (never provisional).
                row.Cell(cTri).Value = r.Trilingual switch
                {
                    TriState.Ok => "OK",
                    TriState.No => "NO",
                    _ => string.Empty,
                };
            }
        }

        using var outMs = new MemoryStream();
        wb.SaveAs(outMs);
        return outMs.ToArray();
    }

    private static void WriteColumn(IXLRow row, int mainCol, int autoCol, LangColumn col)
    {
        if (mainCol <= 0) return;

        if (col.Old == LangValue.Blank)
        {
            // Fill blank cells only with a determinate detection; leave "couldn't tell" blank.
            if (col.Final is ColumnState.Ok or ColumnState.No)
                row.Cell(mainCol).Value = col.Final == ColumnState.Ok ? "OK" : "NO";
        }
        else if (col.Conflict && autoCol > 0 && col.AutoSuggestion is { } s)
        {
            // Existing value kept; proposal goes to the *_AUTO column.
            row.Cell(autoCol).Value = s == ColumnState.Ok ? "OK" : s == ColumnState.No ? "NO" : s.ToString();
        }
    }

    private static Dictionary<string, int> MapHeaders(IXLRow header)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        int last = header.LastCellUsed()?.Address.ColumnNumber ?? 0;
        for (int c = 1; c <= last; c++)
        {
            var name = header.Cell(c).GetString().Trim().ToUpperInvariant();
            if (name.Length > 0 && !map.ContainsKey(name)) map[name] = c;
        }
        return map;
    }

    private static int Find(Dictionary<string, int> cols, string name) =>
        cols.TryGetValue(name, out var c) ? c : -1;

    private static int EnsureColumn(IXLWorksheet ws, IXLRow header, Dictionary<string, int> cols, string name)
    {
        if (cols.TryGetValue(name, out var existing)) return existing;
        int last = header.LastCellUsed()?.Address.ColumnNumber ?? 0;
        int col = last + 1;
        ws.Cell(1, col).Value = name;
        cols[name] = col;
        return col;
    }
}
