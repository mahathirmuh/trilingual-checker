using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace TrilingualChecker.Core.Matching;

/// <summary>
/// Canonical document key (SPEC v2 §5.0). Captures the base number AND the version, is
/// case-insensitive on input, requires exactly 3 digits for {NNN}, and rejects (rather than
/// silently truncates) 4-digit numbers. Equality is on (Base, Version).
/// </summary>
public sealed partial class DocumentKey : IEquatable<DocumentKey>
{
    public string Base { get; }     // e.g. MTI-HRM-DCC-FRM-001
    public string Version { get; }  // normalized: REV000 / A0 / "" (none)

    private DocumentKey(string @base, string version)
    {
        Base = @base;
        Version = version;
    }

    /// <summary>Full key used for grouping/equality: base, plus version when present.</summary>
    public string Full => Version.Length == 0 ? Base : $"{Base}_{Version}";

    // Anchored — validate a masterlist column value end-to-end.
    [GeneratedRegex(@"^(MTI-[A-Z]{2,5}-[A-Z]{2,5}-[A-Z]{2,5}-\d{3})(?!\d)(?:_(REV\.?\s*\d{2,3}|[A-Z]\d))?$",
        RegexOptions.CultureInvariant)]
    private static partial Regex ValidationRx();

    // Bounded — extract from inside a (possibly messy) file name without matching substrings of larger tokens.
    [GeneratedRegex(@"(?<![A-Z0-9])(MTI-[A-Z]{2,5}-[A-Z]{2,5}-[A-Z]{2,5}-\d{3})(?!\d)(?:_(REV\.?\s*\d{2,3}|[A-Z]\d))?",
        RegexOptions.CultureInvariant)]
    private static partial Regex ExtractRx();

    /// <summary>Parse a masterlist Document Number column value (must match the whole string).</summary>
    public static bool TryParseColumn(string? raw, [NotNullWhen(true)] out DocumentKey? key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var m = ValidationRx().Match(Normalize(raw));
        if (!m.Success) return false;
        key = FromMatch(m);
        return true;
    }

    /// <summary>Extract a key from a file name. Returns false if no well-formed token is present
    /// (e.g. a 4-digit number, which is rejected rather than truncated).</summary>
    public static bool TryExtractFromName(string? fileName, [NotNullWhen(true)] out DocumentKey? key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        var m = ExtractRx().Match(Normalize(fileName));
        if (!m.Success) return false;
        key = FromMatch(m);
        return true;
    }

    private static DocumentKey FromMatch(Match m)
    {
        var @base = m.Groups[1].Value;
        var version = m.Groups[2].Success ? NormalizeVersion(m.Groups[2].Value) : string.Empty;
        return new DocumentKey(@base, version);
    }

    /// <summary>Uppercase and unify %20/separators before matching (SPEC §5.0/§5.2).</summary>
    private static string Normalize(string s) =>
        s.Replace("%20", " ").ToUpperInvariant();

    /// <summary>Collapse a version to alphanumerics only: "Rev. 000"/"Rev.000"→"REV000", "A0"→"A0".</summary>
    private static string NormalizeVersion(string raw) =>
        new string(raw.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    public bool Equals(DocumentKey? other) =>
        other is not null && Base == other.Base && Version == other.Version;

    public override bool Equals(object? obj) => Equals(obj as DocumentKey);
    public override int GetHashCode() => HashCode.Combine(Base, Version);
    public override string ToString() => Full;
}
