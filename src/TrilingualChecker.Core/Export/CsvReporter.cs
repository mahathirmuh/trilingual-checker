using System.Globalization;
using System.Text;
using TrilingualChecker.Core.Models;
using TrilingualChecker.Core.Processing;

namespace TrilingualChecker.Core.Export;

/// <summary>
/// Writes changes-report.csv with the audit fields from SPEC v2 §8.3: match status, matched files,
/// extraction status, old vs proposed per language with share %, conflict, old/new Trilingual, flags.
/// </summary>
public static class CsvReporter
{
    private static readonly string[] Header =
    {
        "DocumentNumber","RowNumber","MatchStatus","MatchedFiles","ExtractionStatus",
        "ID_Old","ID_Proposed","ID_Share%","ID_Conflict",
        "EN_Old","EN_Proposed","EN_Share%","EN_Conflict",
        "ZH_Old","ZH_Proposed","ZH_Share%","ZH_Conflict",
        "Trilingual_Old","Trilingual_New","Trilingual_Corrected","NeedsReview","Flags",
    };

    public static string Write(IEnumerable<DocumentResult> results)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", Header.Select(Escape)));

        foreach (var r in results)
        {
            var cells = new[]
            {
                r.DocumentNumber,
                r.RowNumber.ToString(CultureInfo.InvariantCulture),
                r.MatchStatus.ToString(),
                string.Join(" | ", r.Files),
                r.Extraction.ToString(),
                r.Indonesia.Old.ToCell(), r.Indonesia.Detected.ToString(), Pct(r.Indonesia.SharePercent), YesNo(r.Indonesia.Conflict),
                r.Inggris.Old.ToCell(), r.Inggris.Detected.ToString(), Pct(r.Inggris.SharePercent), YesNo(r.Inggris.Conflict),
                r.China.Old.ToCell(), r.China.Detected.ToString(), Pct(r.China.SharePercent), YesNo(r.China.Conflict),
                r.OldTrilingualRaw,
                r.Trilingual.ToString(),
                YesNo(r.TrilingualCorrected),
                YesNo(r.NeedsReview),
                string.Join(" ; ", r.Flags.Select(f => f.Text.Length > 0 ? $"{f.Type}:{f.Text}" : f.Type)),
            };
            sb.AppendLine(string.Join(",", cells.Select(Escape)));
        }

        return sb.ToString();
    }

    private static string Pct(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
    private static string YesNo(bool b) => b ? "Y" : "N";

    private static string Escape(string? s)
    {
        s ??= string.Empty;
        // Neutralize spreadsheet formula injection (OWASP): free-text fields (file names, flag snippets)
        // are document/SharePoint-controlled and could begin with a formula trigger.
        if (s.Length > 0 && s[0] is '=' or '+' or '-' or '@' or '\t')
            s = "'" + s;
        if (s.Contains('"') || s.Contains(',') || s.Contains('\n') || s.Contains('\r'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }
}
