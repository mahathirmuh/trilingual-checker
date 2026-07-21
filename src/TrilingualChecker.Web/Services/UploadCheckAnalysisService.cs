using TrilingualChecker.Core.Detection;
using TrilingualChecker.Core.Extraction;

namespace TrilingualChecker.Web.Services;

public sealed class UploadCheckAnalysisService(ITextExtractor extractor, LanguageDetector detector)
{
    public const long MaxUploadBytes = 20 * 1024 * 1024;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf",
        ".docx",
        ".xlsx",
        ".xls",
        ".doc"
    };

    public async Task<UploadCheckResult> AnalyzeAsync(
        Stream content,
        string fileName,
        long sizeBytes,
        CancellationToken ct = default)
    {
        var extension = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            return UploadCheckResult.Unsupported(fileName, sizeBytes, "Format file belum didukung. Gunakan PDF, DOCX, XLSX, XLS, atau DOC.");
        }

        await using var buffered = new MemoryStream();
        await content.CopyToAsync(buffered, ct);
        buffered.Position = 0;

        var extracted = extractor.Extract(buffered, fileName);
        var detected = detector.Analyze(extracted.Text, extracted.Status);
        var presence = detected.Present();
        var shares = detected.Shares();

        return new UploadCheckResult(
            FileName: fileName,
            SizeBytes: sizeBytes,
            ExtractionStatus: detected.Status,
            IndonesiaDetected: presence["id"],
            EnglishDetected: presence["en"],
            ChineseDetected: presence["zh"],
            IsTrilingual: detected.IsTrilingual(),
            IndonesiaShare: shares["id"],
            EnglishShare: shares["en"],
            ChineseShare: shares["zh"],
            TotalLetters: detected.TotalLetters,
            Notes: BuildNotes(detected),
            ExtractPreview: BuildPreview(extracted.Text));
    }

    public static IReadOnlyList<string> GetAcceptedExtensions() => AllowedExtensions.Order().ToArray();

    private static string BuildNotes(LangResult result)
    {
        var notes = new List<string>();

        switch (result.Status)
        {
            case ExtractionStatus.NeedsOcr:
                notes.Add("Dokumen perlu OCR karena teks tidak terbaca dengan baik.");
                break;
            case ExtractionStatus.Empty:
                notes.Add("Tidak ada teks yang cukup untuk diverifikasi.");
                break;
            case ExtractionStatus.Error:
                notes.Add("Ekstraksi gagal atau format file bermasalah.");
                break;
        }

        if (result.Flags.Count > 0)
        {
            notes.AddRange(result.Flags
                .Select(flag => string.IsNullOrWhiteSpace(flag.Text) ? flag.Type : $"{flag.Type}: {flag.Text}")
                .Distinct(StringComparer.OrdinalIgnoreCase));
        }

        if (notes.Count == 0)
        {
            notes.Add(result.IsTrilingual() ? "Semua bahasa terdeteksi." : "Belum memenuhi syarat trilingual.");
        }

        return string.Join(" | ", notes);
    }

    private static string BuildPreview(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "-";
        }

        var normalized = string.Join(' ', text
            .Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        return normalized.Length <= 180 ? normalized : normalized[..179] + "…";
    }
}

public sealed record UploadCheckResult(
    string FileName,
    long SizeBytes,
    ExtractionStatus ExtractionStatus,
    bool IndonesiaDetected,
    bool EnglishDetected,
    bool ChineseDetected,
    bool IsTrilingual,
    double IndonesiaShare,
    double EnglishShare,
    double ChineseShare,
    int TotalLetters,
    string Notes,
    string ExtractPreview)
{
    public bool IsSupported { get; init; } = true;

    public static UploadCheckResult Unsupported(string fileName, long sizeBytes, string notes) =>
        new(
            FileName: fileName,
            SizeBytes: sizeBytes,
            ExtractionStatus: ExtractionStatus.Error,
            IndonesiaDetected: false,
            EnglishDetected: false,
            ChineseDetected: false,
            IsTrilingual: false,
            IndonesiaShare: 0,
            EnglishShare: 0,
            ChineseShare: 0,
            TotalLetters: 0,
            Notes: notes,
            ExtractPreview: "-")
        {
            IsSupported = false
        };
}
