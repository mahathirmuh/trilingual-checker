using TrilingualChecker.Core.Detection;

namespace TrilingualChecker.Core.Extraction;

/// <summary>Result of extracting text from a single file (SPEC v2 §6).</summary>
/// <param name="Text">Extracted text (may be empty).</param>
/// <param name="Status">Extraction outcome — drives the tri-valued column mapping, never silent NO.</param>
public readonly record struct ExtractedText(string Text, ExtractionStatus Status);

public interface ITextExtractor
{
    /// <summary>Extract text from a file's content. Never throws — failures become
    /// <see cref="ExtractionStatus.Error"/>.</summary>
    ExtractedText Extract(Stream content, string fileName);
}
