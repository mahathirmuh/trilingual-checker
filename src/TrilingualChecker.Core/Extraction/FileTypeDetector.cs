using System.IO.Compression;

namespace TrilingualChecker.Core.Extraction;

public enum FileType { Pdf, Docx, Xlsx, LegacyDoc, LegacyXls, Unknown }

/// <summary>
/// Detect the real file type from content bytes/magic, NOT from the masterlist Ext column (corrupt,
/// SPEC §4) or a possibly-wrong extension (SPEC v2 §6). Extension is used only to disambiguate
/// container formats (OOXML zip → docx vs xlsx; OLE2 → doc vs xls) when content inspection is unclear.
/// </summary>
public static class FileTypeDetector
{
    public static FileType Detect(byte[] data, string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();

        if (HasPrefix(data, 0x25, 0x50, 0x44, 0x46)) // "%PDF"
            return FileType.Pdf;

        if (HasPrefix(data, 0x50, 0x4B, 0x03, 0x04)) // "PK.." OOXML/zip container
            return DetectOoxml(data, ext);

        if (data.Length >= 8 &&
            data[0] == 0xD0 && data[1] == 0xCF && data[2] == 0x11 && data[3] == 0xE0 &&
            data[4] == 0xA1 && data[5] == 0xB1 && data[6] == 0x1A && data[7] == 0xE1) // OLE2
            return DetectOle(ext);

        return ext switch
        {
            ".pdf" => FileType.Pdf,
            ".docx" => FileType.Docx,
            ".xlsx" => FileType.Xlsx,
            ".doc" => FileType.LegacyDoc,
            ".xls" => FileType.LegacyXls,
            _ => FileType.Unknown,
        };
    }

    private static FileType DetectOoxml(byte[] data, string ext)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(data, writable: false), ZipArchiveMode.Read);
            bool word = false, xl = false;
            foreach (var e in zip.Entries)
            {
                if (e.FullName.StartsWith("word/", StringComparison.OrdinalIgnoreCase)) word = true;
                else if (e.FullName.StartsWith("xl/", StringComparison.OrdinalIgnoreCase)) xl = true;
            }
            if (word) return FileType.Docx;
            if (xl) return FileType.Xlsx;
        }
        catch
        {
            // fall through to extension hint
        }
        return ext switch
        {
            ".docx" => FileType.Docx,
            ".xlsx" => FileType.Xlsx,
            _ => FileType.Unknown,
        };
    }

    private static FileType DetectOle(string ext) => ext switch
    {
        ".doc" => FileType.LegacyDoc,
        ".xls" => FileType.LegacyXls,
        // Unknown/blank extension on an OLE2 file: default to .xls. HSSF can actually read it; legacy
        // .doc has no in-process reader (would only Error), so trying xls loses less (SPEC v2 §6).
        _ => FileType.LegacyXls,
    };

    private static bool HasPrefix(byte[] data, params byte[] prefix)
    {
        if (data.Length < prefix.Length) return false;
        for (int i = 0; i < prefix.Length; i++)
            if (data[i] != prefix[i]) return false;
        return true;
    }
}
