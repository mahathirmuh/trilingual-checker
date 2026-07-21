using ClosedXML.Excel;

namespace TrilingualChecker.Core.Export;

public sealed class DataQualityReport
{
    /// <summary>Row numbers whose Ext column holds a URL (the 161 shifted rows, SPEC §4/§10).</summary>
    public List<int> ExtContainsUrlRows { get; } = new();
    /// <summary>Row numbers whose department segment is lowercase (e.g. "occupational…").</summary>
    public List<int> LowercaseDeptRows { get; } = new();
    /// <summary>Header names of columns that are completely empty across all data rows.</summary>
    public List<string> FullyEmptyColumns { get; } = new();
}

/// <summary>
/// Read-only scanner for the §10 data-quality issues. It DETECTS and reports for human-approved
/// preview; it does NOT perform the destructive "shift back" of Ext or drop columns automatically
/// (SPEC v2 §10 — those require a previewed, reversible, opt-in step on the downloaded copy only).
/// </summary>
public sealed class DataQualityScanner
{
    public DataQualityReport Scan(byte[] xlsx, string sheet = "Documents")
    {
        var report = new DataQualityReport();
        using var wb = new XLWorkbook(new MemoryStream(xlsx));
        var ws = wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name, sheet, StringComparison.OrdinalIgnoreCase))
                 ?? wb.Worksheet(1);

        var header = ws.Row(1);
        int lastCol = header.LastCellUsed()?.Address.ColumnNumber ?? 0;
        int lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;

        int extCol = -1, docCol = -1;
        var headerNames = new string[lastCol + 1];
        for (int c = 1; c <= lastCol; c++)
        {
            var name = header.Cell(c).GetString().Trim();
            headerNames[c] = name;
            var u = name.ToUpperInvariant();
            if (u == "EXT") extCol = c;
            else if (u is "DOCUMENT NUMBER" or "DOCUMENTNUMBER") docCol = c;
        }

        var nonEmpty = new bool[lastCol + 1];
        for (int r = 2; r <= lastRow; r++)
        {
            var row = ws.Row(r);
            for (int c = 1; c <= lastCol; c++)
                if (!nonEmpty[c] && row.Cell(c).GetString().Trim().Length > 0) nonEmpty[c] = true;

            if (extCol > 0)
            {
                var ext = row.Cell(extCol).GetString().Trim();
                if (ext.StartsWith("http", StringComparison.OrdinalIgnoreCase)) report.ExtContainsUrlRows.Add(r);
            }
            if (docCol > 0)
            {
                var doc = row.Cell(docCol).GetString().Trim();
                // Only flag when the value looks like a canonical doc number (MTI-{DEPT}-{SEC}-{TYPE}-{NNN})
                // and the DEPT code (2nd segment, a 2–5 letter code) actually contains lowercase — avoids
                // false positives on malformed/empty numbers (SPEC §10 targets the lowercase dept fix).
                var parts = doc.Split('-');
                if (parts.Length >= 5
                    && parts[0].Equals("MTI", StringComparison.OrdinalIgnoreCase)
                    && parts[1].Length is >= 2 and <= 5
                    && parts[1].All(char.IsLetter)
                    && parts[1].Any(char.IsLower))
                    report.LowercaseDeptRows.Add(r);
            }
        }

        for (int c = 1; c <= lastCol; c++)
            if (!nonEmpty[c] && headerNames[c]?.Length > 0) report.FullyEmptyColumns.Add(headerNames[c]);

        return report;
    }
}
