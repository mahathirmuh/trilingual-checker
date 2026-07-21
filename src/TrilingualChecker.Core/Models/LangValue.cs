namespace TrilingualChecker.Core.Models;

/// <summary>Normalized value of a language column (INDONESIA/INGGRIS/CHINA).</summary>
public enum LangValue { Blank, Ok, No }

public static class LangValueParser
{
    /// <summary>Normalize a raw cell. "OK"→Ok, "NO"→No, the known typo "ON"→No (SPEC §10),
    /// empty→Blank. Anything else is treated as Blank (and should be flagged by the loader).</summary>
    public static LangValue Parse(string? raw)
    {
        var v = (raw ?? string.Empty).Trim().ToUpperInvariant();
        return v switch
        {
            "OK" => LangValue.Ok,
            "NO" => LangValue.No,
            "ON" => LangValue.No, // typo of NO
            _ => LangValue.Blank,
        };
    }

    public static string ToCell(this LangValue v) => v switch
    {
        LangValue.Ok => "OK",
        LangValue.No => "NO",
        _ => string.Empty,
    };
}
