using ClosedXML.Excel;
using TrilingualChecker.Core.Matching;
using TrilingualChecker.Core.Models;

namespace TrilingualChecker.Core.Masterlist;

/// <summary>
/// Reads the <c>Documents</c> sheet via ClosedXML (SPEC v2 §12 step 2). Resolves columns by header
/// name (row 1), normalizes language values, parses the version-aware key, and flags data issues.
/// Operates on a stream, so it is fully testable without SharePoint.
/// </summary>
public sealed class MasterlistLoader
{
    public const string DefaultSheet = "Documents";

    private static readonly string[] DocNumHeaders = { "Document Number", "DocumentNumber", "Doc Number" };
    private static readonly string[] TitleHeaders = { "Title" };
    private static readonly string[] StatusHeaders = { "Status" };
    private static readonly string[] LinkHeaders = { "Link" };
    private static readonly string[] IdHeaders = { "INDONESIA", "Indonesia" };
    private static readonly string[] EnHeaders = { "INGGRIS", "Inggris" };
    private static readonly string[] ZhHeaders = { "CHINA", "China" };
    private static readonly string[] TriHeaders = { "Trilingual" };

    public MasterlistData Load(Stream xlsx, string sheetName = DefaultSheet)
    {
        using var wb = new XLWorkbook(xlsx);
        var ws = wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name, sheetName, StringComparison.OrdinalIgnoreCase))
                 ?? wb.Worksheet(1);

        var headerRow = ws.Row(1);
        var cols = MapHeaders(headerRow);

        var warnings = new List<string>();
        int Col(string[] names, bool required = true)
        {
            foreach (var n in names)
                if (cols.TryGetValue(n.Trim().ToUpperInvariant(), out var idx)) return idx;
            if (required) warnings.Add($"Column not found: {names[0]}");
            return -1;
        }

        int cDoc = Col(DocNumHeaders), cTitle = Col(TitleHeaders), cStatus = Col(StatusHeaders);
        int cLink = Col(LinkHeaders, required: false);
        int cId = Col(IdHeaders), cEn = Col(EnHeaders), cZh = Col(ZhHeaders);
        int cTri = Col(TriHeaders, required: false);

        var rows = new List<MasterlistRow>();
        int last = ws.LastRowUsed()?.RowNumber() ?? 1;

        for (int rn = 2; rn <= last; rn++)
        {
            var row = ws.Row(rn);
            string docNum = CellText(row, cDoc);
            if (docNum.Length == 0) continue; // skip blank rows

            string statusText = CellText(row, cStatus);
            bool active = !statusText.Trim().Equals("Superseded", StringComparison.OrdinalIgnoreCase);

            DocumentKey.TryParseColumn(docNum, out var key);
            if (active && key is null)
                warnings.Add($"Row {rn}: Document Number '{docNum}' does not match the canonical format.");

            var idRaw = CellText(row, cId);
            var enRaw = CellText(row, cEn);
            var zhRaw = CellText(row, cZh);
            FlagStray(warnings, rn, "INDONESIA", idRaw);
            FlagStray(warnings, rn, "INGGRIS", enRaw);
            FlagStray(warnings, rn, "CHINA", zhRaw);

            rows.Add(new MasterlistRow
            {
                RowNumber = rn,
                DocumentNumberRaw = docNum,
                Title = CellText(row, cTitle),
                IsActive = active,
                Link = cLink > 0 ? NullIfEmpty(CellText(row, cLink)) : null,
                Indonesia = LangValueParser.Parse(idRaw),
                Inggris = LangValueParser.Parse(enRaw),
                China = LangValueParser.Parse(zhRaw),
                TrilingualRaw = cTri > 0 ? CellText(row, cTri) : string.Empty,
                Key = key,
            });
        }

        var data = new MasterlistData { AllRows = rows, SheetName = ws.Name };
        data.Warnings.AddRange(warnings);
        return data;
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

    private static void FlagStray(List<string> warnings, int rn, string col, string raw)
    {
        var v = raw.Trim().ToUpperInvariant();
        if (v.Length == 0 || v is "OK" or "NO") return;
        warnings.Add(v == "ON"
            ? $"Row {rn}: {col} has stray 'ON' (normalized to NO)."
            : $"Row {rn}: {col} has unexpected value '{raw}' (treated as blank).");
    }

    private static string CellText(IXLRow row, int col) =>
        col <= 0 ? string.Empty : row.Cell(col).GetString().Trim();

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;
}
