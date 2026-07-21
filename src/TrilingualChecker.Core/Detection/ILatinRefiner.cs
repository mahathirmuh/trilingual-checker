namespace TrilingualChecker.Core.Detection;

/// <summary>
/// Optional reinforcement for short / function-word-free Latin segments that the rule-based
/// classifier would otherwise drop to "unknown" (SPEC v2 §7.5). Implemented by NTextCat
/// (<see cref="NTextCatRefiner"/>); defaults to a no-op so the detector works without it.
/// </summary>
public interface ILatinRefiner
{
    /// <summary>Return "id" or "en" when confident; null to defer to "unknown".</summary>
    string? Refine(string segment);
}

/// <summary>No-op refiner: always defers. Used when no language profile is configured.</summary>
public sealed class NullLatinRefiner : ILatinRefiner
{
    public static readonly NullLatinRefiner Instance = new();
    public string? Refine(string segment) => null;
}
