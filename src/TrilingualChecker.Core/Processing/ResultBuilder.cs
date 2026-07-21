using TrilingualChecker.Core.Detection;
using TrilingualChecker.Core.Matching;
using TrilingualChecker.Core.Models;

namespace TrilingualChecker.Core.Processing;

/// <summary>
/// Turns a matched row + aggregated detection into a <see cref="DocumentResult"/> with the tri-valued
/// column mapping and recomputed Trilingual (SPEC v2 §8.1/§8.2). Pure/deterministic → unit-testable.
/// </summary>
public static class ResultBuilder
{
    /// <summary>Build a result for a document that has detection evidence (matched + extracted).</summary>
    public static DocumentResult Build(MasterlistRow row, LangResult agg, MatchStatus status, IEnumerable<string> files)
    {
        var shares = agg.Shares();

        var id = BuildColumn(row.Indonesia, Detect(agg, "id"), shares["id"]);
        var en = BuildColumn(row.Inggris, Detect(agg, "en"), shares["en"]);
        var zh = BuildColumn(row.China, Detect(agg, "zh"), shares["zh"]);

        var result = new DocumentResult
        {
            DocumentNumber = row.Key?.Full ?? row.DocumentNumberRaw,
            RowNumber = row.RowNumber,
            MatchStatus = status,
            Extraction = agg.Status,
            Indonesia = id,
            Inggris = en,
            China = zh,
            OldTrilingualRaw = row.TrilingualRaw,
        };
        result.Files.AddRange(files);
        result.Flags.AddRange(agg.Flags);
        Finalize(result);
        return result;
    }

    /// <summary>Build a result for a row that could not be matched/extracted (no file, ambiguous,
    /// unresolved). All columns become NeedsOcr/blank — never NO.</summary>
    public static DocumentResult BuildUnresolved(MasterlistRow row, MatchStatus status, ExtractionStatus extraction)
    {
        LangColumn Col(LangValue old) => new()
        {
            Old = old,
            Detected = ColumnState.NeedsOcr,
            SharePercent = 0,
            Conflict = false,
            Final = TrilingualRule.IsDeterminate(TrilingualRule.FromValue(old)) ? TrilingualRule.FromValue(old) : ColumnState.NeedsOcr,
            AutoSuggestion = null,
        };

        var result = new DocumentResult
        {
            DocumentNumber = row.Key?.Full ?? row.DocumentNumberRaw,
            RowNumber = row.RowNumber,
            MatchStatus = status,
            Extraction = extraction,
            Indonesia = Col(row.Indonesia),
            Inggris = Col(row.Inggris),
            China = Col(row.China),
            OldTrilingualRaw = row.TrilingualRaw,
        };
        Finalize(result);
        return result;
    }

    /// <summary>Detected state for one language (SPEC v2 §8.1): no evidence → NeedsOcr; an unclassifiable-
    /// dominated doc can't assert NO for id/en → Unknown; otherwise present→Ok / absent→No.</summary>
    private static ColumnState Detect(LangResult agg, string lang)
    {
        if (!agg.HasEvidence) return ColumnState.NeedsOcr;
        var present = agg.Present()[lang];
        if (present) return ColumnState.Ok;
        if (lang != "zh" && agg.Shares()["unknown"] > 0.5) return ColumnState.Unknown;
        return ColumnState.No;
    }

    private static LangColumn BuildColumn(LangValue old, ColumnState detected, double share)
    {
        if (old == LangValue.Blank)
        {
            // Empty cell: fill with the detection (Ok/No); a "couldn't tell" stays unfilled.
            var final = TrilingualRule.IsDeterminate(detected) ? detected : ColumnState.NeedsOcr;
            return new LangColumn
            {
                Old = old,
                Detected = detected,
                SharePercent = Math.Round(share * 100, 1),
                Conflict = false,
                Final = final,
            };
        }

        // Existing value: never overwrite. Conflict only when the detector is determinate AND disagrees.
        var oldState = old == LangValue.Ok ? ColumnState.Ok : ColumnState.No;
        bool conflict = TrilingualRule.IsDeterminate(detected) && detected != oldState;
        return new LangColumn
        {
            Old = old,
            Detected = detected,
            SharePercent = Math.Round(share * 100, 1),
            Conflict = conflict,
            Final = oldState, // keep existing value as final unless the reviewer changes it
            AutoSuggestion = conflict ? detected : null,
        };
    }

    private static void Finalize(DocumentResult r) => RecomputeTrilingual(r);

    /// <summary>Recompute Trilingual (and the "corrected" flag) from the current final column states.
    /// Call after a reviewer changes a column's Final value in the UI (SPEC v2 §8.2).</summary>
    public static void RecomputeTrilingual(DocumentResult r)
    {
        r.Trilingual = TrilingualRule.From(r.Indonesia.Final, r.Inggris.Final, r.China.Final);

        var oldTri = LangValueParser.Parse(r.OldTrilingualRaw);
        if (r.Trilingual != TriState.Indeterminate && oldTri != LangValue.Blank)
        {
            bool oldOk = oldTri == LangValue.Ok;
            bool newOk = r.Trilingual == TriState.Ok;
            r.TrilingualCorrected = oldOk != newOk;
        }
        else
        {
            r.TrilingualCorrected = false;
        }
    }
}
