namespace TrilingualChecker.Core.Detection;

/// <summary>
/// Function-word sets that distinguish Indonesian from English with near-zero overlap
/// (SPEC v2 §7.2). Comparison is OrdinalIgnoreCase; tokens are lowercased before lookup.
/// </summary>
public static class StopWords
{
    public static readonly HashSet<string> Id = new(StringComparer.OrdinalIgnoreCase)
    {
        "yang","dan","di","ke","dari","untuk","dengan","pada","adalah","ini","itu",
        "tidak","tak","saya","kamu","aku","akan","sudah","juga","atau","karena","jika",
        "kalau","bisa","harus","ada","dalam","sebagai","oleh","agar","supaya","namun",
        "tetapi","tapi","lebih","paling","sangat","banyak","semua","setiap","kita",
        "kami","mereka","dia","seperti","hingga","sampai","ketika","saat","selama",
        "tersebut","tentang","menjadi","membuat","dapat","tanpa","setelah","sebelum",
        "berdasarkan","sesuai","wajib","melalui","terhadap","antara","serta","yaitu",
    };

    public static readonly HashSet<string> En = new(StringComparer.OrdinalIgnoreCase)
    {
        "the","and","is","are","was","were","of","to","in","on","at","for","with",
        "that","this","these","those","you","your","we","they","he","she","it","a",
        "an","as","but","or","if","because","when","while","can","will","shall",
        "should","would","could","have","has","had","do","does","did","not","from",
        "by","about","into","through","over","under","more","most","very","all",
        "each","any","only","just","than","then","there","what","which","who","how",
        "why","their","our","its","must","may","within","upon","whether","such",
    };
}
