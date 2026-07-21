using TrilingualChecker.Core.Models;

namespace TrilingualChecker.Core.Masterlist;

/// <summary>Loaded masterlist with the figures used by the §12 step-2 acceptance check.</summary>
public sealed class MasterlistData
{
    public required IReadOnlyList<MasterlistRow> AllRows { get; init; }
    public required string SheetName { get; init; }
    public List<string> Warnings { get; } = new();

    public IReadOnlyList<MasterlistRow> ActiveRows => _active ??= AllRows.Where(r => r.IsActive).ToList();
    private IReadOnlyList<MasterlistRow>? _active;

    public int ActiveCount => ActiveRows.Count;

    /// <summary>Distinct version-less Document Numbers among active rows (≈1305 on the real data).</summary>
    public int UniqueBaseCount => ActiveRows.Where(r => r.Key is not null)
        .Select(r => r.Key!.Base).Distinct(StringComparer.Ordinal).Count();

    /// <summary>Distinct version-aware keys among active rows (higher than UniqueBaseCount — the
    /// version disambiguates many of the v1 "duplicates", SPEC v2 §4/§5).</summary>
    public int UniqueFullKeyCount => ActiveRows.Where(r => r.Key is not null)
        .Select(r => r.Key!.Full).Distinct(StringComparer.Ordinal).Count();

    public int UnparseableActiveKeys => ActiveRows.Count(r => r.Key is null);
}
