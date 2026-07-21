# SPEC — Trilingual Document Checker (Web App, .NET)

Brief untuk dikerjakan di **VS Code + Claude Code**. Drop file ini ke root repo,
lalu instruksikan Claude Code membangun bertahap mengikuti **§11 (urutan kerja)**.
Logika deteksi inti sudah dirancang & diverifikasi di data nyata — ada di **§7**,
tinggal diimplementasi sesuai skeleton C# yang diberikan.

> Tujuan singkat: aplikasi web yang membaca file masterlist Excel + folder dokumen
> (PDF/DOCX/XLSX), mendeteksi bahasa tiap dokumen (Indonesia / English / 中文),
> mengisi & mengoreksi kolom `INDONESIA`/`INGGRIS`/`CHINA`, menghitung ulang
> `Trilingual`, lalu mengekspor Excel hasil + laporan perubahan untuk ditinjau.

---

## 1. Konteks masalah (dari audit data nyata)

Masterlist `Documents` punya **1.692 baris** (1.418 aktif, 274 superseded). Saat ini:
- ~330 dokumen aktif **belum dinilai** bahasanya (kolom kosong).
- Flag `Trilingual` **tidak konsisten** dengan 3 kolom bahasanya → 11 baris mismatch
  (Lampiran A) yang harus dikoreksi.
- Ada kerusakan data minor yang sekalian dibereskan (§9).

Penilaian bahasa manual lambat & rawan salah → aplikasi ini mengotomasinya, dengan
**manusia tetap memutuskan** untuk kasus konflik (§8).

---

## 2. Stack (web-based, .NET)

**Rekomendasi: ASP.NET Core + Blazor Server (.NET 8 LTS atau lebih baru).**
Alasan: pemrosesan file (parse Excel/PDF/DOCX, deteksi bahasa) berat dan jalan di
server; Blazor Server membuat seluruh aplikasi satu bahasa (C#), upload & tabel
review gampang, tanpa perlu API + SPA terpisah.

Alternatif kalau tim lebih suka: **ASP.NET Core Web API + frontend SPA** (React/
Blazor WASM) — sah, tapi semua library parsing tetap di backend.

NuGet (Claude Code: verifikasi versi stabil terbaru & lisensi sebelum dipakai):

| Kebutuhan | Paket | Catatan lisensi |
|---|---|---|
| Baca/tulis XLSX | **ClosedXML** | MIT — aman. (EPPlus v5+ non-komersial, hindari untuk internal-komersial.) |
| Ekstrak teks PDF | **UglyToad.PdfPig** | Apache-2.0 — aman. (Hindari iText7: AGPL.) |
| Baca DOCX (+ legacy .doc/.xls) | **NPOI** | Apache-2.0; menangani .doc/.docx/.xls/.xlsx sekaligus. Atau `DocumentFormat.OpenXml` (MIT) untuk .docx modern saja. |
| Deteksi bahasa ID vs EN | **NTextCat** | port language-ID statistik, ada profil ind/eng/zho. 中文 tetap via aksara (§7), tak butuh lib. |
| OCR (opsional, PDF hasil scan) | **Tesseract** (+ render halaman→gambar via `Docnet.Core`/`PDFtoImage`) | untuk dokumen tanpa layer teks (§9). |

`dotnet new blazorserver -n TrilingualChecker` sebagai titik awal.

---

## 3. Alur aplikasi (UI)

Empat langkah, satu alur kerja:

1. **Upload** — pengguna unggah `Masterlist.xlsx` dan dokumen (ZIP folder file,
   atau pilih folder). Tampilkan ringkasan: jumlah baris aktif, jumlah file.
2. **Match & Process** — sistem mencocokkan file ke baris (§4), mengekstrak teks
   (§7), mendeteksi bahasa, lalu menampilkan progress. Tampilkan ringkasan match:
   *matched / unmatched / ambiguous*.
3. **Review** — tabel hasil: per dokumen tampilkan deteksi (ID/EN/中文 + share %),
   nilai lama vs usulan, dan **kolom konflik yang bisa pengguna setujui/ubah**
   (human-in-the-loop, §8). Baris ber-flag (`mixed`/`unknown`/`NEEDS_OCR`) ditandai.
4. **Export** — unduh `Masterlist - Auto-filled.xlsx` + `changes-report.csv`.

State pemrosesan dipegang server (Blazor Server). Untuk set besar (1.400+ file),
proses async + progress; jangan blokir UI.

---

## 4. Input & skema masterlist

Sheet **`Documents`** (header baris 1, 30 kolom). Kolom yang dipakai:

- `Document Number` — **KUNCI kanonik**. Format `MTI-{DEPT}-{SEC}-{TYPE}-{NNN}_{Versi}`
  (versi: `Rev.000` / `Rev. 000` / `A0`). Regex tervalidasi 100%:
  `MTI-[A-Z]{2,5}-[A-Z]{2,5}-[A-Z]{2,5}-\d{2,3}`.
- `Title` — `"{Document Number} - {judul}"`.
- `Status` — `Superseded` atau kosong (**kosong = aktif; proses hanya yang aktif**).
- `Link` — URL SharePoint (opaque token, **bukan** nama file → jangan untuk matching).
- `INDONESIA`, `INGGRIS`, `CHINA` — target. Nilai `OK`/`NO`/kosong. Ada 1 nilai
  nyasar `ON` (typo `NO`) → normalisasi.
- `Trilingual` — turunan: `OK` jika ketiga kolom = `OK`.
- `Ext` — **161 baris tergeser berisi URL** (rusak, §9) → jangan andalkan untuk
  menebak tipe; tipe dideteksi dari file nyata.
- `File Name` — **hanya judul**, bukan nama file → jangan untuk matching.

Fakta penting: 1.418 baris aktif tapi `Document Number` unik hanya **1.305** →
~113 nomor kembar antar baris aktif → matching harus tahan ambiguitas (§5).

---

## 5. Matching file lokal → baris masterlist

1. Untuk tiap file, ekstrak token nomor dokumen dari **nama file** dengan regex §4.
   Normalisasi: uppercase; samakan `%20`/spasi/underscore; `Rev.000` ≈ `Rev. 000`.
2. Cocokkan ke baris dengan `Document Number` sama (setelah normalisasi).
3. **Satu dokumen bisa >1 file** (versi 中文 sering file terpisah; perhatikan akhiran
   `_CHN`). Kelompokkan semua file per `Document Number`.
4. **Tie-break** saat satu nomor cocok ke beberapa baris aktif: utamakan baris yang
   punya `Link`; kalau masih ambigu, cocokkan via kemiripan `Title`, atau tandai
   `AMBIGUOUS` dan masukkan laporan — **jangan menebak**.
5. Catat file tak tercocok & baris tanpa file.

---

## 7. Deteksi bahasa — algoritma inti (implementasi C#)

Strategi: **中文 deterministik via aksara Han** (andal, tak berbagi alfabet);
**ID vs EN** pada sisa teks Latin via skor kata-fungsi (cepat) dengan NTextCat
sebagai penguat; segmen tanpa sinyal jelas → `Unknown` (di-flag, **tidak dipaksa
berlabel**); segmen pendek dipercaya lebih rendah. Ambang "hadir" = share ≥ 2%.

### 7.1 Hitung aksara Han (rune-based, benar untuk supplementary plane)

```csharp
static int CountHan(string text)
{
    int n = 0;
    foreach (var r in text.EnumerateRunes())
    {
        int c = r.Value;
        if ((c >= 0x3400 && c <= 0x4DBF) ||   // CJK Ext A
            (c >= 0x4E00 && c <= 0x9FFF) ||   // CJK Unified
            (c >= 0xF900 && c <= 0xFAFF) ||   // Compatibility Ideographs
            (c >= 0x20000 && c <= 0x2A6DF))   // CJK Ext B
            n++;
    }
    return n;
}
```

### 7.2 Kata-fungsi pembeda ID vs EN (nyaris nol irisan)

```csharp
static readonly HashSet<string> StopId = new(StringComparer.OrdinalIgnoreCase) {
  "yang","dan","di","ke","dari","untuk","dengan","pada","adalah","ini","itu",
  "tidak","tak","saya","kamu","aku","akan","sudah","juga","atau","karena","jika",
  "kalau","bisa","harus","ada","dalam","sebagai","oleh","agar","supaya","namun",
  "tetapi","tapi","lebih","paling","sangat","banyak","semua","setiap","kita",
  "kami","mereka","dia","seperti","hingga","sampai","ketika","saat","selama",
  "tersebut","tentang","menjadi","membuat","dapat","tanpa","setelah","sebelum",
  "berdasarkan","sesuai","wajib","melalui","terhadap","antara","serta","yaitu"
};
static readonly HashSet<string> StopEn = new(StringComparer.OrdinalIgnoreCase) {
  "the","and","is","are","was","were","of","to","in","on","at","for","with",
  "that","this","these","those","you","your","we","they","he","she","it","a",
  "an","as","but","or","if","because","when","while","can","will","shall",
  "should","would","could","have","has","had","do","does","did","not","from",
  "by","about","into","through","over","under","more","most","very","all",
  "each","any","only","just","than","then","there","what","which","who","how",
  "why","their","our","its","must","may","within","upon","whether","such"
};
```

### 7.3 Kontrak hasil + klasifikasi + agregasi

```csharp
public record LangResult {
    public Dictionary<string,int> Counts = new(){{"id",0},{"en",0},{"zh",0},{"unknown",0}};
    public int TotalLetters, Segments;
    public List<(string Type, string Text)> Flags = new(); // "mixed" | "unknown"
    public Dictionary<string,double> Shares()
        => Counts.ToDictionary(k => k.Key, k => TotalLetters==0?0:(double)k.Value/TotalLetters);
    public Dictionary<string,bool> Present(double min=0.02)
        => new(){ {"id",Shares()["id"]>=min},{"en",Shares()["en"]>=min},{"zh",Shares()["zh"]>=min} };
    public bool IsTrilingual(double min=0.02) => Present(min).Values.All(v=>v);
}

// Klasifikasi satu segmen Latin -> "id" | "en" | "mixed" | "unknown".
// Default skor kata-fungsi; opsional perkuat dengan NTextCat (lihat catatan).
static string ClassifyLatin(string seg) {
    var words = Regex.Matches(seg.ToLowerInvariant(), @"\p{L}+").Select(m=>m.Value).ToList();
    if (words.Count == 0) return "unknown";
    int id = words.Count(StopId.Contains), en = words.Count(StopEn.Contains);
    if (id == 0 && en == 0) return "unknown";
    int lo = Math.Min(id,en), hi = Math.Max(id,en);
    if (lo > 0 && (double)lo/hi >= 0.5) return "mixed";
    return id >= en ? "id" : "en";
}

// Analyze satu blob teks (hasil ekstraksi satu file).
public static LangResult Analyze(string text) {
    text = (text ?? "").Replace('\u00A0',' ');
    var r = new LangResult();
    r.Counts["zh"] = CountHan(text);

    // buang Han, segmentasi per baris/kalimat
    var latin = Regex.Replace(text, @"[\u3400-\u4DBF\u4E00-\u9FFF\uF900-\uFAFF]", " ");
    var segs = Regex.Split(latin, @"[\r\n]+|(?<=[.!?。！？;:])\s+")
                    .Select(s=>s.Trim()).Where(s=>Regex.IsMatch(s,@"\p{L}")).ToList();
    r.Segments = segs.Count;

    double idC=0, enC=0, unkC=0;
    foreach (var seg in segs) {
        int letters = Regex.Matches(seg, @"\p{L}").Count;
        int nWords  = Regex.Matches(seg, @"\p{L}+").Count;
        switch (ClassifyLatin(seg)) {
            case "id": idC += letters; break;
            case "en": enC += letters; break;
            case "mixed":
                idC += letters/2.0; enC += letters/2.0;
                if (seg.Length > 14) r.Flags.Add(("mixed", Clip(seg))); break;
            default: // unknown
                unkC += letters;
                if (nWords >= 4 && seg.Length > 20) r.Flags.Add(("unknown", Clip(seg))); break;
        }
    }
    r.Counts["id"]=(int)Math.Round(idC); r.Counts["en"]=(int)enC;
    r.Counts["unknown"]=(int)Math.Round(unkC);
    r.TotalLetters = r.Counts.Values.Sum();
    return r;
}

// Gabungkan beberapa file jadi satu status dokumen.
public static LangResult Aggregate(IEnumerable<LangResult> parts) {
    var a = new LangResult();
    foreach (var p in parts) {
        foreach (var k in a.Counts.Keys.ToList()) a.Counts[k]+=p.Counts[k];
        a.Segments += p.Segments; a.Flags.AddRange(p.Flags);
    }
    a.TotalLetters = a.Counts.Values.Sum();
    return a;
}

static string Clip(string s, int n=90){ s=Regex.Replace(s,@"\s+"," ").Trim(); return s.Length<=n?s:s[..(n-1)]+"…"; }
```

**Catatan NTextCat (penguat ID/EN opsional):** untuk teks pendek/judul tanpa
kata-fungsi, klasifikasi kata-fungsi bisa jatuh ke `unknown`. Perkuat dengan
NTextCat: muat ranker dari profil bahasa, panggil klasifikasi, ambil top hasil di
antara `ind`/`eng`. Sisipkan di `ClassifyLatin` sebelum fallback kata-fungsi, mirip
flag `USE_LINGUA` di prototipe Python. Verifikasi API NTextCat versi terpasang.

**Per dokumen:** `Aggregate(files.Select(Analyze))` → `Present()` memetakan ke kolom
(`true→OK`, `false→NO`); `Flags` → catatan untuk peninjau.

**Keterbatasan jujur:** PDF hasil scan (tanpa layer teks) → ekstraksi kosong, perlu
OCR atau flag `NEEDS_OCR` (§9). 中文 dalam pinyin (huruf Latin) tak terhitung sebagai
中文 (jarang di set ini).

---

## 8. Output (human-in-the-loop — JANGAN timpa diam-diam)

1. **`Masterlist - Auto-filled.xlsx`** (via ClosedXML, pertahankan struktur):
   - kolom bahasa **kosong** → diisi hasil deteksi;
   - kolom bahasa **sudah ada nilainya** → JANGAN ditimpa; jika deteksi beda, tulis
     usulan ke kolom baru `INDONESIA_AUTO`/`INGGRIS_AUTO`/`CHINA_AUTO` + kolom
     `CONFLICT` (Y/N) supaya peninjau memutuskan di UI;
   - `Trilingual` dihitung **ulang murni dari 3 kolom final** (memperbaiki 11 mismatch).
2. **`changes-report.csv`** — per dokumen: Document Number, status match
   (matched/unmatched/ambiguous), nilai lama vs usulan per bahasa, share %, flag.
3. (Opsional) refresh sheet `SUMMARY TOTAL DOCS` — pivot saat ini usang (menyebut
   1.386 total / 1.181 aktif vs aktual 1.692 / 1.418).

Di UI Review, perubahan yang disetujui pengguna yang masuk ke file final.

---

## 9. Edge cases

- **PDF tanpa layer teks** (scan) → `PdfPig` kembalikan teks kosong → OCR (Tesseract)
  atau tandai `NEEDS_OCR`, jangan diam-diam dianggap "tak ada bahasa".
- **Legacy `.doc`/`.xls`** → NPOI bisa, atau konversi via LibreOffice headless.
- **File terenkripsi/rusak** → tangkap exception, tandai, lanjutkan.
- **File tak tercocok / baris tanpa file** → masuk laporan.
- **Banyak file per dokumen** (`_CHN` dst) → agregasi (§7).
- **Data rusak**: 161 `Ext` berisi URL; 1 dept `occupational…` huruf kecil; 1 nilai
  `ON` → `NO`.

---

## 10. Data-quality fix (opsional, sekalian)

Geser balik 161 `Ext` yang berisi URL; samakan dept `occupational Health and Safety`
→ `Occupational…`; `ON` → `NO`; konfirmasi 3 kolom kosong total (`PIC DCC`,
`DONE STATUS REVISI BY USER`, `DATE SEND REF`) — mungkin bisa dibuang.

---

## 11. Urutan kerja untuk Claude Code

1. Scaffold Blazor Server + halaman Upload (terima `.xlsx` + ZIP file).
2. Loader masterlist (ClosedXML): baca `Documents`, filter aktif, normalisasi kolom
   bahasa. Uji: cetak jumlah aktif & unik.
3. Matcher file→baris (§5). Uji: berapa matched/unmatched/ambiguous.
4. Adapter ekstraksi teks per format (PdfPig / NPOI / OpenXML). Uji di 5–10 file.
5. Implementasi `LanguageDetector` (§7) + unit test untuk: pure ID, pure EN, pure 中文,
   campur ID/EN, campur ID/中文, agregasi 3 file → trilingual.
6. Halaman Review (tabel + persetujuan konflik) + Export (ClosedXML + CSV).
7. **Regresi**: jalankan di seluruh set; pastikan 11 baris Lampiran A muncul di
   laporan sebagai terkoreksi; cek subset manual.
8. (Opsional) OCR untuk PDF scan + data-quality fix §10.

Saran: minta Claude Code mengerjakan **langkah 1–3 dulu** dan tunjukkan hasil match
sebelum lanjut — jauh lebih rapi daripada minta semuanya sekaligus.

---

## 12. Ekstensi opsional (kalau mau lebih dari deteksi keberadaan)

- **Classifier ID/EN buatan sendiri**: NTextCat sudah berbasis statistik (ML). Untuk
  presence-detection, akurasinya akan setara aturan (karena ID/EN/中文 mudah dipisah)
  — ML di sini menyamai, bukan mengalahkan. Ukur dulu dengan gold set sebelum melatih.
- **Cek paritas terjemahan** (ML yang benar-benar bernilai): bukan "bahasa apa yang
  ada", tapi "apakah versi EN benar terjemahan dari versi ID?" → embedding multibahasa
  (mis. via ONNX Runtime memuat model seperti LaBSE / multilingual-E5), hitung
  kemiripan antar versi. Aturan tak bisa melakukan ini. Relevan kalau target masterlist
  adalah memastikan paritas, bukan sekadar keberadaan.

---

## Lampiran A — 11 baris mismatch (target regresi)

Baris aktif yang flag `Trilingual`-nya tak sesuai 3 kolom bahasanya. Tool harus
menyetel `Trilingual` murni dari 3 kolom final, sehingga ke-11 ini terkoreksi:

| Document Number | Trilingual | ID | EN | CN |
|---|---|---|---|---|
| MTI-HRM-DCC-FRM-001_Rev.000 | OK | NO | OK | NO |
| MTI-HRM-DCC-FRM-003_Rev. 000 | OK | NO | OK | NO |
| MTI-OHS-SRT-FRM-089_Rev. 000 | OK | NO | OK | OK |
| MTI-OHS-SRT-FRM-017_Rev. 000 | NO | OK | OK | OK |
| MTI-OHS-SRT-FRM-018_Rev. 000 | NO | OK | OK | OK |
| MTI-OHS-TRA-FRM-001_Rev. 000 | NO | OK | OK | OK |
| MTI-OHS-TRA-FRM-005_Rev. 000 | NO | OK | OK | OK |
| MTI-OHS-TRA-FRM-010_Rev. 000 | NO | OK | OK | OK |
| MTI-OHS-OIH-FRM-013_Rev. 000 | NO | OK | OK | OK |
| MTI-OHS-OIH-FRM-014_Rev. 000 | NO | OK | OK | OK |
| MTI-OHS-OIH-FRM-019_Rev. 000 | NO | OK | OK | OK |

Tiga teratas: ditandai `Trilingual=OK` padahal 3 kolom belum lengkap (flag terlalu
optimis). Delapan sisanya: 3 kolom `OK` tapi `Trilingual=NO` (flag ketinggalan).
