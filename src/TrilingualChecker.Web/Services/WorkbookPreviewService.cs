using ClosedXML.Excel;

namespace TrilingualChecker.Web.Services;

public sealed class WorkbookPreviewService(IHostEnvironment environment, ILogger<WorkbookPreviewService> logger)
{
    private readonly Lazy<WorkbookPreviewSnapshot> _snapshot = new(() => LoadSnapshot(environment, logger));

    public WorkbookPreviewSnapshot GetSnapshot() => _snapshot.Value;

    private static WorkbookPreviewSnapshot LoadSnapshot(IHostEnvironment environment, ILogger logger)
    {
        try
        {
            var path = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", "contoh.xlsx"));
            if (!File.Exists(path))
            {
                return WorkbookPreviewSnapshot.Empty("File `contoh.xlsx` tidak ditemukan di root proyek.");
            }

            using var workbook = new XLWorkbook(path);
            var worksheet = workbook.Worksheet(1);
            var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;
            var rows = new List<WorkbookPreviewRow>();

            for (var rowNumber = 1; rowNumber <= lastRow; rowNumber++)
            {
                var documentCode = Cell(worksheet, rowNumber, "G");
                var title = Cell(worksheet, rowNumber, "H");
                var fileUrl = Cell(worksheet, rowNumber, "O");

                if (string.IsNullOrWhiteSpace(documentCode)
                    && string.IsNullOrWhiteSpace(title)
                    && string.IsNullOrWhiteSpace(fileUrl))
                {
                    continue;
                }

                rows.Add(new WorkbookPreviewRow(
                    RowNumber: rowNumber,
                    Sequence: Cell(worksheet, rowNumber, "A"),
                    Department: Cell(worksheet, rowNumber, "B"),
                    Section: Cell(worksheet, rowNumber, "C"),
                    DocumentType: Cell(worksheet, rowNumber, "D"),
                    Number: Cell(worksheet, rowNumber, "E"),
                    Revision: Cell(worksheet, rowNumber, "F"),
                    DocumentCode: documentCode,
                    Title: title,
                    Extension: Cell(worksheet, rowNumber, "N"),
                    FileUrl: fileUrl,
                    AssessmentNote: Cell(worksheet, rowNumber, "P"),
                    ReviewStatus: Cell(worksheet, rowNumber, "Q"),
                    IndonesiaFlag: Cell(worksheet, rowNumber, "V"),
                    EnglishFlag: Cell(worksheet, rowNumber, "W"),
                    ChineseFlag: Cell(worksheet, rowNumber, "X"),
                    TrilingualFlag: Cell(worksheet, rowNumber, "Y"),
                    FinalFlag: Cell(worksheet, rowNumber, "Z"),
                    Reviewer: Cell(worksheet, rowNumber, "AA")));
            }

            return new WorkbookPreviewSnapshot(
                FileName: Path.GetFileName(path),
                TotalRows: rows.Count,
                Rows: rows,
                IsAvailable: rows.Count > 0,
                Message: rows.Count > 0 ? null : "Tidak ada baris yang bisa ditampilkan dari `contoh.xlsx`.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Gagal memuat preview workbook contoh.");
            return WorkbookPreviewSnapshot.Empty("Preview `contoh.xlsx` gagal dimuat.");
        }
    }

    private static string Cell(IXLWorksheet worksheet, int rowNumber, string column)
    {
        var value = worksheet.Cell($"{column}{rowNumber}").GetValue<string>();
        return value.Trim();
    }
}

public sealed record WorkbookPreviewSnapshot(
    string FileName,
    int TotalRows,
    IReadOnlyList<WorkbookPreviewRow> Rows,
    bool IsAvailable,
    string? Message)
{
    public static WorkbookPreviewSnapshot Empty(string message) =>
        new(string.Empty, 0, [], false, message);
}

public sealed record WorkbookPreviewRow(
    int RowNumber,
    string Sequence,
    string Department,
    string Section,
    string DocumentType,
    string Number,
    string Revision,
    string DocumentCode,
    string Title,
    string Extension,
    string FileUrl,
    string AssessmentNote,
    string ReviewStatus,
    string IndonesiaFlag,
    string EnglishFlag,
    string ChineseFlag,
    string TrilingualFlag,
    string FinalFlag,
    string Reviewer);
