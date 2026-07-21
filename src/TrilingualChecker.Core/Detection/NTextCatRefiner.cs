using NTextCat;

namespace TrilingualChecker.Core.Detection;

/// <summary>
/// NTextCat-backed reinforcement (SPEC v2 §7.5): when the rule-based classifier finds no
/// function-word signal, ask NTextCat and accept only an Indonesian/English verdict.
/// </summary>
/// <remarks>
/// License note (SPEC v2 Lampiran B.1): NTextCat code is MIT; the bundled language profiles are
/// LGPL-2.1 (van Noord) / CC-BY-SA (Wikipedia-derived ind/eng/zho) — both permit commercial use,
/// but CC-BY-SA imposes attribution + share-alike if profile files are redistributed.
/// Use <see cref="TryCreate"/> so a missing/invalid profile degrades to the no-op refiner.
/// </remarks>
public sealed class NTextCatRefiner : ILatinRefiner
{
    private readonly RankedLanguageIdentifier _identifier;

    public NTextCatRefiner(string profilePath)
    {
        var factory = new RankedLanguageIdentifierFactory();
        using var fs = File.OpenRead(profilePath);
        _identifier = factory.Load(fs);
    }

    /// <summary>Create a refiner from a profile XML, or fall back to the no-op refiner if the
    /// profile is missing/unreadable. Never throws — the rule-based detector still works.</summary>
    public static ILatinRefiner TryCreate(string? profilePath)
    {
        if (string.IsNullOrWhiteSpace(profilePath) || !File.Exists(profilePath))
            return NullLatinRefiner.Instance;
        try
        {
            return new NTextCatRefiner(profilePath);
        }
        catch
        {
            return NullLatinRefiner.Instance;
        }
    }

    public string? Refine(string segment)
    {
        if (string.IsNullOrWhiteSpace(segment)) return null;

        // Only trust the top-ranked language. Match the code defensively: the bundled Wikipedia-derived
        // profiles populate the 2-letter wiki code ("id"/"en") into the ISO field, while other profiles
        // use the 3-letter ISO 639 code ("ind"/"eng"). Accept either (SPEC v2 §7.5 / Lampiran B.1).
        foreach (var (lang, _) in _identifier.Identify(segment))
        {
            var code = (lang.Iso639_2T ?? string.Empty).Trim().ToLowerInvariant();
            if (code is "ind" or "id") return "id";
            if (code is "eng" or "en") return "en";
            return null; // top result is some other language → defer to "unknown"
        }
        return null;
    }
}
