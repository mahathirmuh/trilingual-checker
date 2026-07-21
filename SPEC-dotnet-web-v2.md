# SPEC v2 — Trilingual Document Checker (Web App, .NET, sumber SharePoint/OneDrive)

> **Revisi v2 atas `SPEC-dotnet-web.md`.** Dua perubahan besar:
> 1. **Sumber data = SharePoint/OneDrive via Microsoft Graph** (BUKAN upload file). Auth **app-only/daemon**. Masterlist dibaca dari SharePoint; output **diunduh lokal** (sumber tak pernah ditimpa).
> 2. **Perbaikan dari audit spec v1** (lihat **Lampiran B** untuk ringkasan & justifikasi tiap perubahan, termasuk dua klaim audit yang **dikoreksi**).
>
> Logika deteksi inti tetap dari v1 §7, dengan beberapa koreksi kebenaran yang sudah diverifikasi di .NET. Kerjakan bertahap mengikuti **§12 (urutan kerja)**.

Tujuan singkat: aplikasi web yang **menyambung ke SharePoint/OneDrive**, membaca masterlist Excel + dokumen (PDF/DOCX/XLSX), mendeteksi bahasa tiap dokumen (Indonesia / English / 中文), mengisi & mengoreksi kolom `INDONESIA`/`INGGRIS`/`CHINA`, menghitung ulang `Trilingual`, lalu **mengunduh** Excel hasil + laporan perubahan untuk ditinjau manusia.

---

## 1. Konteks masalah (dari audit data nyata)

Masterlist `Documents` punya **1.692 baris** (1.418 aktif, 274 superseded). Saat ini:
- ~330 dokumen aktif **belum dinilai** bahasanya (kolom kosong).
- Flag `Trilingual` **tidak konsisten** dengan 3 kolom bahasanya → 11 baris mismatch (Lampiran A) yang harus dikoreksi.
- Ada kerusakan data minor yang sekalian dibereskan (§10).

Penilaian manual lambat & rawan salah → aplikasi mengotomasinya, dengan **manusia tetap memutuskan** untuk kasus konflik (§8). File **tidak diunggah**; sistem mengambil sendiri dari SharePoint/OneDrive (§3).

---

## 2. Stack (web-based, .NET)

**Rekomendasi: ASP.NET Core + Blazor Server (.NET 8 LTS atau lebih baru).** Pemrosesan file berat & jalan di server; Blazor Server membuat seluruh aplikasi satu bahasa (C#). **Catatan penting:** pekerjaan batch JANGAN diikat ke circuit Blazor — pakai background worker (§11.1).

NuGet (verifikasi versi stabil terbaru & lisensi sebelum dipakai):

| Kebutuhan | Paket | Catatan lisensi |
|---|---|---|
| **Akses SharePoint/OneDrive** | **Microsoft.Graph** (Graph SDK) | MIT — aman. |
| **Auth app-only** | **Azure.Identity** (`ClientSecretCredential`/`ClientCertificateCredential`) | MIT — aman. |
| Baca/tulis XLSX | **ClosedXML** | MIT. (EPPlus v5+ = Polyform Noncommercial → hindari untuk internal-komersial.) **Catatan round-trip: lihat §8.4 — ClosedXML TIDAK mempertahankan PivotTable/chart.** |
| Ekstrak teks PDF | **UglyToad.PdfPig** | Apache-2.0. **Masih pra-1.0 (0.1.x, mis. 0.1.15)** → pin versi, hindari alpha. (Hindari iText7: AGPL.) |
| Baca DOCX modern | **DocumentFormat.OpenXml** | MIT — **dipakai sebagai extractor utama .docx** (alasan: bukan karena NPOI gagal — lihat Lampiran B.2 — tapi karena kontrak ekstraksi eksplisit & ringan). |
| Baca legacy `.doc`/`.xls` | **NPOI** | Apache-2.0. `.xls`/HSSF matang di paket inti; `.doc`/HWPF di paket scratchpad, terbatas (Word 97; Word 6/95 via `HWPFOldDocument`). Fallback `.doc` bermasalah → LibreOffice headless. |
| Deteksi ID vs EN | **NTextCat** | **Kode MIT.** Profil `ind/eng/zho` yang dipakai = turunan Wikipedia (**CC-BY-SA**) — **boleh komersial** dengan kewajiban **atribusi + share-alike**; profil TextCat van Noord asli = LGPL-2.1 (boleh komersial). Lihat Lampiran B.1. |
| OCR (opsional, PDF scan) | **Tesseract** (charlesw, **Apache-2.0**) + render halaman via **Docnet.Core** (wrapper MIT; PDFium BSD-3) / **PDFtoImage** (MIT) | Bawa native binary (PDFium/leptonica) + `tessdata` (`ind`/`eng`/`chi_sim`) — cek lisensi tessdata sebelum aktif. |

`dotnet new blazorserver -n TrilingualChecker`.

---

## 2b. Autentikasi & koneksi SharePoint/OneDrive (BARU)

**Model: app-only / daemon** (tanpa user login), cocok untuk batch tak terjaga.

1. **Registrasi aplikasi Azure AD (Entra ID)**: buat App Registration, tambahkan **application permission** Graph yang minimal:
   - Baca dokumen + masterlist + crawl library → **`Sites.Read.All`** (atau `Files.Read.All`). Karena output **diunduh lokal**, **tidak perlu izin tulis** (least-privilege).
   - **Admin consent** sekali di awal.
2. **Kredensial**: gunakan `ClientSecretCredential` atau (lebih baik) `ClientCertificateCredential` via **Azure.Identity**; suntik `GraphServiceClient` lewat DI. Simpan secret/cert di secret store (User Secrets/Key Vault), **jangan** di repo/appsettings ter-commit.
3. **Konfigurasi target** (appsettings/secret): `TenantId`, `ClientId`, kredensial, dan **lokasi crawl**: `SiteId`/`SiteUrl` + `DriveId` atau path library/folder dokumen.
4. **Resolusi `Link` per baris** (§5): Graph `GET /shares/{shareId}/driveItem`, di mana `shareId` = URL sharing yang di-encode (`"u!" + Base64Url(url)`). Verifikasi bentuk API pada versi SDK terpasang.

> Keamanan: prinsip least-privilege (read-only), kredensial di luar repo, log audit akses, dan transport HTTPS. Ini menutup gap authn yang tak ada di v1.

---

## 3. Alur aplikasi (UI) — tanpa upload

Lima langkah:

1. **Connect & Configure** — aplikasi sudah ter-otentikasi app-only (§2b). Pengguna memilih/mengonfirmasi: lokasi **Masterlist.xlsx** di SharePoint dan **library/folder dokumen** untuk crawl. Uji koneksi & tampilkan ringkasan (nama site/drive, jumlah item terlihat).
2. **Discover & Resolve** — baca masterlist (§4), filter aktif. Untuk tiap baris: **resolve `Link` via Graph** bila ada; untuk baris tanpa `Link`, siapkan pencocokan via crawl (§5). Tampilkan ringkasan match: *resolved-by-link / matched-by-crawl / unmatched / ambiguous*.
3. **Process** — unduh tiap file (stream), **ekstrak teks (§6)**, deteksi bahasa (§7) — **unduh → proses → buang** (jangan tahan semua teks di memori). Tampilkan progress; jalan di background worker dengan **retry/throttling Graph** & **cancellation** (§11).
4. **Review** — tabel hasil per dokumen: deteksi (ID/EN/中文 + share %), status ekstraksi (`Ok`/`NeedsOcr`/`Error`), nilai lama vs usulan, dan **kolom konflik yang bisa pengguna setujui/ubah** (human-in-the-loop, §8). Baris ber-flag (`mixed`/`unknown`/`NEEDS_OCR`/`AMBIGUOUS`) ditandai.
5. **Export (unduh)** — unduh `Masterlist - Auto-filled.xlsx` + `changes-report.csv`. **Sumber di SharePoint tidak ditulis ulang.**

State batch dipegang **background job (job-id)**, bukan circuit; reconnect/refresh tetap bisa melihat progress (§11).

---

## 4. Input & skema masterlist

Sheet **`Documents`** (header baris 1, 30 kolom). Kolom dipakai:

- `Document Number` — **KUNCI kanonik**. Format `MTI-{DEPT}-{SEC}-{TYPE}-{NNN}_{Versi}` (versi: `Rev.000` / `Rev. 000` / `A0`). **Regex v2 (lihat §5.0):** menangkap versi + ber-anchor + `\d{3}`.
- `Title` — `"{Document Number} - {judul}"`.
- `Status` — `Superseded` atau kosong (**kosong = aktif; proses hanya yang aktif**).
- `Link` — **URL SharePoint sharing (opaque)**. **Perubahan v2:** Link **TIDAK** dipakai untuk mencocokkan *nama file*, tapi **DIPAKAI sebagai lokator file langsung** — di-resolve via Graph `/shares/{id}/driveItem` (§5.1). Ini sumber file utama untuk baris yang memilikinya.
- `INDONESIA`, `INGGRIS`, `CHINA` — target. Nilai `OK`/`NO`/kosong. Ada 1 nilai nyasar `ON` (typo `NO`) → normalisasi.
- `Trilingual` — turunan: `OK` jika ketiga kolom = `OK`. Dihitung ulang dari 3 kolom **final pasca-review** (§8.2).
- `Ext` — **161 baris tergeser berisi URL** (rusak, §10) → jangan andalkan untuk tipe; **tipe dideteksi dari byte file nyata** (§6).
- `File Name` — **hanya judul**, bukan nama file → jangan untuk matching.

Fakta: 1.418 baris aktif, `Document Number` unik hanya **1.305** → ~113 nomor kembar **menurut kunci v1 yang buang versi**. Dengan kunci versi-aware (§5.0) + resolusi `Link`, sebagian besar kolisi ini hilang; matching harus tetap tahan sisa ambiguitas (§5.4).

---

## 5. Matching dokumen → baris (HYBRID: Link-resolve dulu, lalu crawl)

### 5.0 Kunci kanonik versi-aware (perbaikan v1)
Untuk path crawl dan validasi kolom, gunakan regex yang **menangkap versi**, **ber-anchor**, dan `\d{3}`:

- **Validasi kolom (anchored):** `^MTI-[A-Z]{2,5}-[A-Z]{2,5}-[A-Z]{2,5}-\d{3}(?:_(?:Rev\.?\s*\d{2,3}|[A-Z]\d))?$`
- **Ekstraksi dari nama file (berbatas):** sama, tanpa `^...$`, tapi pakai batas `(?<![A-Z0-9])...(?![A-Z0-9])` agar tak match substring.
- **Selalu uppercase dulu** (`ToUpperInvariant`) **kedua sisi** sebelum match (atau pakai `RegexOptions.IgnoreCase`) — menghindari kegagalan pada dept lowercase (§10).
- **Kunci grup = `(base + versi-ternormalisasi)`**; normalisasi versi: hapus spasi, samakan `Rev.000`≈`Rev. 000`.

> Catatan: `\d{2,3}` v1 menerima 2-digit & **memotong diam-diam** 4-digit (`…-0017`→`…-001`). `{NNN}` = 3 digit, jadi pakai `\d{3}` ber-anchor; tolak & laporkan yang tak sesuai, jangan dipotong.

### 5.1 Path A — resolusi via `Link` (utama)
Untuk tiap baris aktif yang punya `Link`: `shareId = "u!" + Base64Url(Link)`, lalu `GET /shares/{shareId}/driveItem` → unduh konten. **Ini melewati seluruh pencocokan nama file** → menyelesaikan ambiguitas kunci untuk baris ber-Link. Tangani Link kedaluwarsa/akses-ditolak sebagai `unmatched` + alasan (§9).

### 5.2 Path B — crawl + cocokkan (untuk baris tanpa Link)
Crawl library/folder terkonfigurasi (Graph, paginasi `@odata.nextLink`). Untuk tiap file: ekstrak token kunci versi-aware (§5.0) dari **nama item**; normalisasi (`%20`/spasi/underscore). Cocokkan ke baris berdasarkan **kunci versi-aware**.

### 5.3 Banyak file per dokumen
Satu dokumen bisa >1 file (versi 中文 sering terpisah; akhiran `_CHN`). **Kelompokkan per kunci penuh (base+versi)**; strip akhiran bahasa (`_CHN`, dst) **setelah** versi diparse agar file CHN menempel ke revisi yang benar (cegah kontaminasi `Aggregate`, §7).

### 5.4 Tie-break (saat satu kunci masih cocok ke beberapa baris aktif)
1. Setelah versi disertakan, mayoritas kasus selesai.
2. **JANGAN** memakai "ada-tidaknya `Link`" sebagai pemutus (Link irelevan untuk identitas baris — itu menebak).
3. Sisa ambigu: cocokkan via **kemiripan Title** dengan aturan eksplisit — bandingkan nama file vs `Title` **setelah prefix Document Number dibuang**, metrik **token-set Jaccard** (atau Levenshtein ternormalisasi), **threshold terima** (mis. ≥0.6) **dan margin** minimum antar dua kandidat teratas (mis. ≥0.15). Bila tak ada yang lolos / margin tipis → tandai **`AMBIGUOUS`**, surface semua kandidat ke UI, **jangan menebak**.

### 5.5 Pelaporan coverage
Catat & rekonsiliasi pada granularitas **(base+versi)**: `resolved-by-link`, `matched-by-crawl`, `unmatched-files`, `rows-without-file`, `ambiguous`. Self-check: matched + rows-without-file + ambiguous = baris aktif. Masukkan ke `changes-report.csv` (§8.3).

---

## 6. Ekstraksi teks (BARU — bagian yang hilang di v1)

Mengubah file ter-unduh → satu blob teks ternormalisasi untuk `Analyze(text)` (§7).

1. **Deteksi tipe dari byte/magic**, **bukan** dari kolom `Ext` (rusak) maupun ekstensi yang bisa salah: cek signature (PDF `%PDF`, ZIP-container `PK\x03\x04` untuk docx/xlsx, OLE2 `D0CF11E0` untuk legacy doc/xls).
2. **Adapter per format** (kontrak: `(string text, ExtractionStatus status)`):
   - **PDF** → PdfPig; gabungkan teks semua halaman. Jika total teks ≈ kosong (di bawah ambang, mis. < `MinTextChars`), set `status = NeedsOcr` (PDF scan), **bukan** "tak ada bahasa".
   - **DOCX** → DocumentFormat.OpenXml; **wajib** sertakan body, **header/footer, dan sel tabel (termasuk tabel bersarang)** — konten non-Indonesia kerap hanya di header/tabel.
   - **XLSX** → ClosedXML/OpenXml; linearkan semua sheet (gabung teks sel non-kosong).
   - **Legacy `.doc`/`.xls`** → NPOI (HWPF/HSSF); fallback LibreOffice headless bila gagal.
3. **Normalisasi**: ganti ` `→spasi (sudah di `Analyze`), rapikan whitespace; encoding via API library (umumnya sudah Unicode).
4. **Hasil per file** → `LangResult` ber-`Status` (§7.3). Banyak file → `Aggregate` (§7) dengan **propagasi status** (§7.4).
5. **Empty vs NeedsOcr vs Error** dibedakan di sini dan dibawa ke output (§8) — **jangan** biarkan teks kosong diam-diam jadi `NO`.

---

## 7. Deteksi bahasa — algoritma inti (C#, dengan koreksi v2)

Strategi tetap: **中文 deterministik via aksara Han**; **ID vs EN** via skor kata-fungsi (+NTextCat sebagai penguat — lihat §7.5); segmen tanpa sinyal → `Unknown` (di-flag); ambang "hadir" = share ≥ 2% **plus syarat bukti minimum** (§7.3, perbaikan kepekaan dokumen pendek).

### 7.1 Deteksi Han (rune-based) + strip yang SIMETRIS & aman-surrogate

```csharp
static bool IsHan(int c) =>
    (c >= 0x3400 && c <= 0x4DBF) ||   // CJK Ext A
    (c >= 0x4E00 && c <= 0x9FFF) ||   // CJK Unified
    (c >= 0xF900 && c <= 0xFAFF) ||   // Compatibility Ideographs
    (c >= 0x20000 && c <= 0x2A6DF);   // CJK Ext B (supplementary)

static int CountHan(string text) {
    int n = 0;
    foreach (var r in text.EnumerateRunes()) if (IsHan(r.Value)) n++;
    return n;
}

// Strip Han secara rune-based -> selalu konsisten dengan CountHan, termasuk Ext B.
// (JANGAN pakai char-class regex \uXXXXX untuk supplementary plane — lihat catatan.)
static string StripHan(string text) {
    var sb = new System.Text.StringBuilder(text.Length);
    foreach (var r in text.EnumerateRunes()) sb.Append(IsHan(r.Value) ? ' ' : r.ToString());
    return sb.ToString();
}
```

> **Jebakan .NET yang dihindari:** di character class regex, ` 0` di-parse sebagai ` ` + `'0'` (cocok EN QUAD & digit `0`, **bukan** U+20000). Maka strip Han dilakukan rune-based, bukan regex char-class — sekaligus memperbaiki asimetri v1 (Ext B dihitung tapi tak di-strip).

### 7.2 Kata-fungsi pembeda ID vs EN
(Identik v1 — `StopId`/`StopEn` `HashSet<string>` `OrdinalIgnoreCase`. Tidak diubah.)

### 7.3 Kontrak hasil + klasifikasi + agregasi (dengan koreksi)

```csharp
public enum ExtractionStatus { Ok, Empty, NeedsOcr, Error }

public record LangResult {
    public Dictionary<string,int> Counts = new(){{"id",0},{"en",0},{"zh",0},{"unknown",0}};
    public int TotalLetters, Segments;
    public List<(string Type, string Text)> Flags = new(); // "mixed" | "unknown" | "NEEDS_OCR" | "ERROR"
    public ExtractionStatus Status = ExtractionStatus.Ok;
    public const int MinEvidenceLetters = 40; // kalibrasi via gold set (§11.6)

    public Dictionary<string,double> Shares()
        => Counts.ToDictionary(k => k.Key, k => TotalLetters==0 ? 0 : (double)k.Value/TotalLetters);

    // Bukti cukup untuk dipercaya? (mengatasi kepekaan ambang pada dokumen pendek)
    public bool HasEvidence => Status == ExtractionStatus.Ok && TotalLetters >= MinEvidenceLetters;

    // Hitung Shares sekali, pakai ulang (hindari alokasi berulang).
    public Dictionary<string,bool> Present(double min = 0.02) {
        var s = Shares();
        return new() {
            {"id", s["id"] >= min},
            {"en", s["en"] >= min},
            // guard absolut untuk zh: cegah stempel/nama 1-2 karakter memicu "hadir"
            {"zh", s["zh"] >= min && Counts["zh"] >= 3}
        };
    }
    public bool IsTrilingual(double min = 0.02) { var p = Present(min); return p["id"] && p["en"] && p["zh"]; }
}

static string ClassifyLatin(string seg) {
    var words = Regex.Matches(seg.ToLowerInvariant(), @"\p{L}+").Select(m => m.Value).ToList();
    if (words.Count == 0) return "unknown";
    int id = words.Count(StopId.Contains), en = words.Count(StopEn.Contains);
    if (id == 0 && en == 0) return "unknown"; // (NTextCat sebagai penguat di sini — §7.5)
    int lo = Math.Min(id, en), hi = Math.Max(id, en);
    if (lo > 0 && (double)lo/hi >= 0.5) return "mixed";
    return id > en ? "id" : "en"; // tie nonzero sudah jadi "mixed"; pakai '>' (lihat catatan)
}

public static LangResult Analyze(string text, ExtractionStatus status = ExtractionStatus.Ok) {
    text = (text ?? "").Replace(' ', ' ');
    var r = new LangResult { Status = status };
    r.Counts["zh"] = CountHan(text);

    var latin = StripHan(text); // rune-based, simetris dengan CountHan
    var segs = Regex.Split(latin, @"[\r\n]+|(?<=[.!?。！？;:])\s+")
                    .Select(s => s.Trim()).Where(s => Regex.IsMatch(s, @"\p{L}")).ToList();
    r.Segments = segs.Count;

    double idC = 0, enC = 0, unkC = 0;
    foreach (var seg in segs) {
        int letters = Regex.Matches(seg, @"\p{L}").Count;
        int nWords  = Regex.Matches(seg, @"\p{L}+").Count;
        switch (ClassifyLatin(seg)) {
            case "id": idC += letters; break;
            case "en": enC += letters; break;
            case "mixed":
                idC += letters/2.0; enC += letters/2.0;
                if (seg.Length > 14) r.Flags.Add(("mixed", Clip(seg))); break;
            default:
                unkC += letters;
                if (nWords >= 4 && seg.Length > 20) r.Flags.Add(("unknown", Clip(seg))); break;
        }
    }
    // KOREKSI: pembulatan konsisten untuk ketiganya (v1 men-truncate 'en' → bias turun di ambang).
    r.Counts["id"]      = (int)Math.Round(idC);
    r.Counts["en"]      = (int)Math.Round(enC);
    r.Counts["unknown"] = (int)Math.Round(unkC);
    r.TotalLetters = r.Counts.Values.Sum();

    // Tandai kondisi "tak ada teks" agar TIDAK dipetakan ke NO (§8).
    if (r.TotalLetters == 0 && status == ExtractionStatus.Ok)
        r.Status = ExtractionStatus.Empty;
    return r;
}

public static LangResult Aggregate(IEnumerable<LangResult> parts) {
    var a = new LangResult();
    var worst = ExtractionStatus.Ok;
    foreach (var p in parts) {
        foreach (var k in a.Counts.Keys.ToList()) a.Counts[k] += p.Counts[k];
        a.Segments += p.Segments; a.Flags.AddRange(p.Flags);
        if (p.Status > worst) worst = p.Status; // propagasi status terburuk
        if (p.Status == ExtractionStatus.NeedsOcr) a.Flags.Add(("NEEDS_OCR", ""));
    }
    a.Status = worst;
    a.TotalLetters = a.Counts.Values.Sum();
    return a;
}

static string Clip(string s, int n = 90){ s = Regex.Replace(s, @"\s+"," ").Trim(); return s.Length<=n ? s : s[..(n-1)]+"…"; }
```

> Catatan kepekaan & unit: `TotalLetters` mencampur **rune Han** (zh) dengan **huruf Latin** (id/en/unknown) — ini aproksimasi presence yang disengaja, tapi (a) `HasEvidence` mensyaratkan bukti minimum, dan (b) guard `Counts["zh"] >= 3` mencegah false-positive 中文 dari stempel pendek. Pertimbangkan kalibrasi ambang via gold set (§11.6).

### 7.4 Pemetaan ke kolom (lihat §8 untuk kontrak tri-nilai)
`Aggregate(files.Select(f => Analyze(f.text, f.status)))` → bila `HasEvidence` **false** atau `Status != Ok`: kolom → `NEEDS_OCR`/kosong + flag (**bukan `NO`**). Bila `HasEvidence` true: `Present()` → `true→OK`, `false→NO`. `Flags` → catatan peninjau.

### 7.5 NTextCat — penguat (DIPROMOSIKAN dari opsional → disarankan)
Karena judul/segmen pendek tanpa kata-fungsi jatuh ke `unknown` dan bisa menyebabkan **`NO` palsu** untuk ID/EN, gunakan NTextCat untuk segmen yang `ClassifyLatin`-nya `unknown`: muat ranker profil, klasifikasi, ambil top di antara `ind`/`eng`. Sisipkan sebelum fallback `unknown`. Verifikasi API versi terpasang. (Lisensi: lihat Lampiran B.1 — boleh komersial, perhatikan atribusi CC-BY-SA.)

**Keterbatasan jujur:** PDF scan → `NeedsOcr` (bukan "tak ada bahasa"). 中文 dalam pinyin (Latin) tak terhitung sebagai 中文.

---

## 8. Output (human-in-the-loop — JANGAN timpa diam-diam) — diunduh lokal

### 8.1 Pemetaan kolom **tri-nilai** (perbaikan kritis)
Per bahasa per dokumen:
- **Bukti tak cukup / ekstraksi gagal/scan** (`!HasEvidence` atau `Status != Ok`) → tulis **`NEEDS_OCR`** (atau biarkan kosong) + flag. **JANGAN tulis `NO`.**
- **Bukti cukup**: `Present()` → kolom kosong diisi (`OK`/`NO`); kolom **sudah berisi** → JANGAN ditimpa, tulis usulan ke `INDONESIA_AUTO`/`INGGRIS_AUTO`/`CHINA_AUTO` + `CONFLICT` (Y/N).
- Dokumen ber-flag `mixed`/`unknown`/`AMBIGUOUS` → set `CONFLICT=Y` agar selalu ditinjau.

### 8.2 Recompute `Trilingual`
Dihitung **ulang murni dari 3 kolom final pasca-review** (setelah manusia menyelesaikan semua `CONFLICT=Y`). Baris dengan konflik tak terselesaikan atau `NEEDS_OCR` → `Trilingual` dibiarkan kosong/di-flag, **bukan** dihitung dari nilai provisional. Ini memperbaiki ke-11 baris Lampiran A (kedua arah).

### 8.3 `changes-report.csv` (diperluas untuk audit)
Per dokumen: `Document Number` (dengan versi), `match_status` (resolved-by-link/matched-by-crawl/unmatched/ambiguous), `matched_file_names`, `extraction_status` (ok/empty/needs_ocr/error), nilai lama vs usulan per bahasa, `share%`, `total_letters`/confidence, `CONFLICT`, `flags`, `final_decision` + approver + timestamp.

### 8.4 File hasil
- **`Masterlist - Auto-filled.xlsx`** (ClosedXML) — **diunduh lokal**, sumber SharePoint tak disentuh.
- **Catatan ClosedXML:** load+save **TIDAK** mempertahankan **PivotTable** (dok resmi: tidak menyimpan konten pivot dengan benar) maupun **chart**, dan sebagian format bisa berubah. Maka: kerjakan dari salinan unduhan, **rebuild** sheet `SUMMARY TOTAL DOCS` (jangan andalkan refresh pivot), dan verifikasi round-trip pada `Masterlist.xlsx` nyata.

Di UI Review, hanya perubahan yang disetujui pengguna yang masuk ke file final.

---

## 9. Edge cases

- **PDF tanpa layer teks (scan)** → `status = NeedsOcr` (§6) → OCR (Tesseract) atau tetap flag `NEEDS_OCR`; **jangan** jadi `NO`.
- **Link kedaluwarsa / akses ditolak** (Path A) → `unmatched` + alasan, coba Path B (crawl).
- **Graph throttling (HTTP 429)** → hormati `Retry-After`, exponential backoff, retry; paginasi via `@odata.nextLink` (§11).
- **Legacy `.doc`/`.xls`** → NPOI; fallback LibreOffice headless.
- **File terenkripsi/rusak** → tangkap exception → `status = Error` + flag, lanjutkan; flag **harus** sampai ke `changes-report.csv` & pemetaan kolom (bukan sekadar log).
- **Banyak file per dokumen** (`_CHN`) → agregasi per kunci penuh (§5.3/§7).
- **Data rusak**: 161 `Ext` berisi URL; 1 dept `occupational…` huruf kecil; 1 nilai `ON` → `NO`.

---

## 10. Data-quality fix (opsional, AMAN — hanya pada salinan unduhan)

Terapkan **hanya** pada `Masterlist - Auto-filled.xlsx` (jangan in-place; sumber SharePoint read-only):
- **Geser balik 161 `Ext` berisi URL**: definisikan geseran persis (deteksi per-baris kolom mana yang tergeser & offset), hasilkan **preview/diff untuk disetujui**, catat di `changes-report.csv`, reversible.
- `occupational Health and Safety` → `Occupational…`; `ON` → `NO`.
- **Drop 3 kolom kosong** (`PIC DCC`, `DONE STATUS REVISI BY USER`, `DATE SEND REF`) — **opt-in**, hanya setelah **verifikasi programatik kosong-total di semua 1.692 baris**, dan **tidak** digabung dalam pass yang sama dengan geseran Ext (hindari kekacauan indeks kolom).

---

## 11. Non-fungsional / operasional (BARU)

1. **Background job, bukan circuit Blazor.** Worker (`IHostedService`/Channel queue) dengan **job-id**; persist hasil per-file inkremental (SQLite/temp) agar reconnect/restart bisa lihat progress/resume. Sediakan **`CancellationToken`** + tombol Cancel.
2. **Graph resilience**: handle 429/`Retry-After`, backoff, paginasi, timeout per-file; batasi konkurensi unduhan.
3. **Memori**: pola **unduh → `Analyze` → buang teks**; simpan hanya `LangResult` ringkas per file. Tetapkan batas konkurensi & ukuran file maksimum.
4. **Keamanan**: app-only least-privilege (read-only), kredensial di secret store, audit akses, HTTPS. (Tanpa upload → risiko zip-slip v1 hilang.)
5. **Konkurensi multi-pengguna**: isolasi state/working-dir per job-id.
6. **Gold set & ambang akurasi**: siapkan N dokumen berlabel (stratifikasi ID/EN/中文/mixed/scan); ukur presisi/recall presence per bahasa + exact-match `Trilingual`; tetapkan ambang terima sebelum auto-fill dipercaya; **kalibrasi ambang 2% & `MinEvidenceLetters`** terhadap set ini.

---

## 12. Urutan kerja untuk Claude Code

1. Scaffold Blazor Server + **koneksi Graph app-only (§2b)** + halaman Connect/Configure (pilih masterlist & library). Uji koneksi.
2. **Loader masterlist** (ClosedXML via Graph): baca `Documents`, filter aktif, normalisasi kolom bahasa. **Uji (acceptance): cetak `1418` aktif & `1305` unik.**
3. **Matcher hybrid (§5)**: Path A resolve `Link`; Path B crawl + kunci versi-aware. Uji: laporkan resolved-by-link / matched-by-crawl / unmatched / ambiguous (+ target rekonsiliasi §5.5).
4. **Adapter ekstraksi (§6)** per format + deteksi tipe dari byte. Uji 5–10 file: assert teks non-kosong pada file baik, dan `NeedsOcr` pada satu PDF scan dikenal.
5. **`LanguageDetector` (§7)** + unit test: pure ID, pure EN, pure 中文, campur ID/EN, campur ID/中文, agregasi 3 file → trilingual, **teks kosong → `NeedsOcr` (bukan NO)**, **stempel 2 Han → zh tetap NO**, **judul tanpa kata-fungsi**.
6. **Review (tabel + persetujuan konflik, tri-nilai §8.1)** + Export unduh (ClosedXML + CSV, rebuild SUMMARY §8.4).
7. **Regresi**: jalankan di seluruh set; pastikan 11 baris Lampiran A muncul di laporan sebagai terkoreksi; ukur terhadap gold set (§11.6); cek subset manual (tetapkan ukuran sampel).
8. (Opsional) OCR untuk PDF scan + data-quality fix §10 (aman, pada salinan).

Saran: kerjakan **langkah 1–3 dulu** dan tunjukkan hasil match (berapa via Link vs crawl) sebelum lanjut.

---

## 13. Ekstensi opsional (kalau mau lebih dari deteksi keberadaan)

- **Classifier ID/EN buatan sendiri**: untuk presence-detection, akurasi setara aturan — ML menyamai, bukan mengalahkan. Ukur dengan gold set dulu.
- **Cek paritas terjemahan** (ML bernilai nyata): "apakah versi EN benar terjemahan versi ID?" via embedding multibahasa (LaBSE / multilingual-E5 melalui ONNX Runtime — keduanya punya port ONNX). **Prasyarat (jujur):** butuh **ekstraksi pasangan segmen bilingual yang sejajar** (detektor §7 hanya keluarkan share agregat, bukan pasangan segmen), penanganan tokenizer di luar ONNX, footprint memori model, dan ambang paritas yang **juga** perlu gold set.

---

## Lampiran A — 11 baris mismatch (target regresi) — TIDAK BERUBAH (sudah terverifikasi konsisten)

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

Tiga teratas: `Trilingual=OK` padahal 3 kolom belum lengkap. Delapan sisanya: 3 kolom `OK` tapi `Trilingual=NO`. Recompute §8.2 mengoreksi semuanya.

---

## Lampiran B — Ringkasan perubahan dari v1 & justifikasi audit

**Perubahan arsitektur:** sumber = SharePoint/OneDrive via Graph (no upload); auth app-only; output diunduh; +§2b, +§6, +§11.

**Perbaikan terverifikasi (di .NET):**
- **match-1/4/5/6** (kunci buta-versi, regex tak ber-anchor, `\d{2,3}` memotong 4-digit, `[A-Z]` case-sensitive) → §5.0 + resolusi Link (§5.1).
- **out-1/algo-7/edge-1** (ekstraksi kosong ditulis `NO`) → kontrak tri-nilai + `ExtractionStatus` + propagasi `Aggregate` (§6,§7.3,§8.1).
- **dq-1/dq-2** (geser Ext destruktif) → §10 hanya pada salinan, dengan preview & cek programatik.
- **algo-3/out-5** (`(int)enC` truncate) → `Math.Round` konsisten (§7.3).
- **algo-1/algo-2** (Ext B tak di-strip; jebakan `\uXXXXX`) → strip Han rune-based (§7.1).
- **algo-6/algo-5** (kepekaan ambang dokumen pendek; unit campur) → `HasEvidence` + guard `zh>=3` (§7.3).
- **algo-9** (judul → `unknown` → NO palsu) → NTextCat dipromosikan (§7.5).
- **arch-1/arch-2** (durabilitas & memori) → §11. **consist-1/2/3/5/6/7** (§6 hilang, gold set, zip-slip, authn, persistence, acceptance) → §6/§2b/§11/§12.
- **out-4** (ClosedXML tak pertahankan pivot/chart) → §8.4 rebuild SUMMARY.

**Dua temuan audit yang DIKOREKSI (jangan ikut asumsi salahnya):**
- **B.1 — NTextCat BUKAN non-komersial.** Kode MIT; profil `ind/eng/zho` = turunan **Wikipedia (CC-BY-SA)**, profil TextCat asli = **LGPL-2.1** — **keduanya boleh komersial**. Sisa yang valid: isi sel lisensi + penuhi **atribusi/share-alike CC-BY-SA** bila file profil diredistribusi.
- **B.2 — NPOI `.docx` tidak inferior.** `XWPFWordExtractor` NPOI **memang** mengekstrak header/footer/tabel (termasuk bersarang). Kita tetap pilih `DocumentFormat.OpenXml` untuk kontrol eksplisit, **bukan** karena NPOI menjatuhkan teks.
