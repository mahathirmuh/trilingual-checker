# Analisis Proyek Trilingual Checker

## 1. Tujuan Dokumen

Dokumen ini merangkum hasil analisis teknis terhadap proyek `trilingual checker` agar dapat dipakai untuk:

- onboarding developer baru
- memahami arsitektur dan alur kerja utama
- menyiapkan pekerjaan lanjutan seperti refactor, hardening, CI/CD, dan deployment
- menjadi referensi cepat terhadap modul, dependensi, dan area risiko

## 2. Ringkasan Eksekutif

`Trilingual Checker` adalah aplikasi web internal berbasis `.NET 10` yang membaca masterlist Excel dan dokumen sumber langsung dari SharePoint/OneDrive melalui Microsoft Graph. Sistem kemudian:

1. membaca masterlist dokumen
2. mencari file yang sesuai dari link atau hasil crawl folder dokumen
3. mengekstrak teks dari file
4. mendeteksi keberadaan bahasa Indonesia, Inggris, dan Chinese
5. membangun hasil final per dokumen
6. menampilkan review manual sebelum ekspor

Kekuatan utama proyek ini adalah pemisahan domain yang cukup sehat antara `Core`, `Web`, dan `Tests`, disertai cakupan test yang baik untuk aturan bisnis utama. Kelemahan utamanya ada pada sisi production readiness: belum ada CI/CD, belum ada deployment automation, belum ada persistence job, dan masih ada warning keamanan dependency saat restore/build.

## 3. Struktur Solusi

Struktur utama solusi:

```text
trilingual checker/
|-- src/
|   |-- TrilingualChecker.Core/
|   |   |-- Detection/
|   |   |-- Export/
|   |   |-- Extraction/
|   |   |-- Masterlist/
|   |   |-- Matching/
|   |   |-- Models/
|   |   |-- Processing/
|   |   `-- SharePoint/
|   `-- TrilingualChecker.Web/
|       |-- Components/
|       |-- Properties/
|       |-- Services/
|       `-- wwwroot/
|-- tests/
|   `-- TrilingualChecker.Tests/
|-- docs/
|-- README.md
|-- SPEC-dotnet-web.md
|-- SPEC-dotnet-web-v2.md
|-- NuGet.config
`-- TrilingualChecker.slnx
```

### 3.1 Pembagian Project

#### `src/TrilingualChecker.Core`

Library domain yang berisi hampir seluruh business logic.

- `Detection`: logika deteksi bahasa dan agregasi hasil
- `Extraction`: ekstraksi teks dari PDF, DOCX, XLSX, XLS, dan format terkait
- `Masterlist`: pembacaan dan normalisasi sheet `Documents`
- `Matching`: pencocokan file hasil crawl dengan baris masterlist
- `Processing`: orkestrasi pipeline end-to-end
- `SharePoint`: adapter ke Microsoft Graph dan konfigurasi sumber data
- `Export`: pembentukan workbook hasil dan CSV report
- `Models`: model status/row/value yang dipakai lintas domain

#### `src/TrilingualChecker.Web`

Host aplikasi web berbasis ASP.NET Core dan Blazor Server.

- `Program.cs`: composition root, DI container, middleware, endpoint download
- `Components/Pages/Home.razor`: layar pemicu proses dan monitoring progress
- `Components/Pages/Review.razor`: review hasil dan ekspor
- `Services/JobManager.cs`: background orchestration stateful untuk satu job aktif

#### `tests/TrilingualChecker.Tests`

Project test berbasis xUnit untuk domain logic inti, tanpa ketergantungan langsung pada host web.

## 4. Teknologi dan Dependensi Utama

### 4.1 Runtime dan Framework

- `.NET 10`
- `ASP.NET Core`
- `Blazor Server`
- `xUnit` untuk testing

### 4.2 Dependensi Core

Dependensi utama pada `TrilingualChecker.Core.csproj`:

- `Azure.Identity`: autentikasi app-only terhadap Entra ID
- `Microsoft.Graph`: akses SharePoint/OneDrive
- `ClosedXML`: baca/tulis workbook Excel
- `DocumentFormat.OpenXml`: ekstraksi `.docx`
- `PdfPig`: ekstraksi teks PDF
- `NPOI`: dukungan `.xls`
- `NTextCat`: refinement klasifikasi Latin pendek

Catatan penting:

- project menargetkan pembacaan langsung dari SharePoint, bukan upload manual
- dependency override untuk paket rentan sudah dicoba, tetapi warning keamanan masih muncul saat `dotnet test`

## 5. Arsitektur Logis

Arsitektur yang dipakai adalah pola `thin web host + rich domain core`.

- `Web` bertugas sebagai antarmuka, bootstrap, dan endpoint output
- `Core` memegang aturan bisnis, pipeline, ekstraksi, matching, deteksi, dan export
- `Tests` memverifikasi perilaku domain secara terisolasi

Pendekatan ini membuat domain logic dapat diuji tanpa harus menjalankan server web sungguhan.

## 6. Alur Kerja Utama Sistem

### 6.1 Bootstrap Aplikasi

Saat aplikasi dijalankan:

1. `Program.cs` membuat `WebApplicationBuilder`
2. service Blazor Server dan Razor Components didaftarkan
3. konfigurasi `SharePointOptions` dibind dari `appsettings` dan secret store
4. `IDocumentSource` dipilih:
   - `GraphDocumentSource` bila konfigurasi lengkap
   - `UnconfiguredDocumentSource` bila belum lengkap
5. `ITextExtractor`, `LanguageDetector`, dan `JobManager` didaftarkan ke DI
6. middleware web diaktifkan lalu root komponen dimount

### 6.2 Jalur Pemrosesan Dokumen

Saat user menekan `Start processing`:

1. `Home.razor` memanggil `JobManager.Start()`
2. `JobManager` membuat background task dan progress reporter
3. `ProcessingService.RunAsync()` dijalankan
4. masterlist dibuka dari SharePoint
5. setiap row aktif dicoba resolve melalui `Link`
6. row yang gagal resolve dilanjutkan ke mode crawl
7. folder dokumen dicrawl melalui Graph
8. hasil crawl dicocokkan ke row masterlist dengan `Matcher`
9. file yang cocok diunduh satu per satu
10. konten file diekstrak oleh `TextExtractor`
11. teks dianalisis oleh `LanguageDetector`
12. hasil file digabungkan dan diubah menjadi `DocumentResult`
13. hasil disimpan pada `ProcessingSummary`
14. UI `Review` menampilkan hasil dan user dapat melakukan override manual
15. file hasil diunduh melalui endpoint `/download/masterlist` dan `/download/report`

### 6.3 Interaksi Dengan Layanan Eksternal

Layanan eksternal utama hanya Microsoft Graph/SharePoint:

- buka workbook masterlist
- resolve share link pada kolom `Link`
- crawl folder dokumen
- unduh file untuk ekstraksi

Tidak ditemukan integrasi database, queue, cache, atau third-party API lain pada repo ini.

## 7. Peran Modul Kunci

### `ProcessingService`

Pusat orkestrasi batch. Bertanggung jawab untuk:

- load masterlist
- resolve link
- crawl dokumen
- membangun work unit
- memproses file secara bounded parallel
- mengumpulkan hasil final

### `LanguageDetector`

Menentukan keberadaan bahasa dari hasil ekstraksi:

- Chinese dideteksi melalui bukti karakter Han
- teks Latin dipecah dan diklasifikasikan untuk Indonesia vs English
- hasil file dapat diagregasi untuk satu dokumen

### `Matcher`

Menentukan file hasil crawl mana yang sesuai dengan row masterlist:

- memahami `Document Number`
- mempertimbangkan versi
- memakai title similarity untuk tie-break tertentu
- memberi status `MatchedByCrawl`, `NoFile`, atau `Ambiguous`

### `ResultBuilder`

Membangun model hasil final untuk UI dan export:

- mengisi nilai usulan
- menjaga nilai existing agar tidak ditimpa sembarangan
- menandai konflik
- menghitung ulang `Trilingual`

### `JobManager`

Mengelola job dari sisi web:

- start/cancel
- menyimpan state proses
- menyimpan progress
- menyimpan summary hasil
- memicu refresh UI melalui event `Changed`

## 8. Konvensi Coding dan Pola Implementasi

### 8.1 Konvensi Penamaan

Repo cukup konsisten mengikuti standar C#:

- class/file: `PascalCase`
- interface: prefix `I`
- field privat: `_camelCase`
- method async: suffix `Async`
- test method: deskriptif berbasis perilaku

Contoh:

- `ProcessingService`
- `GraphDocumentSource`
- `IDocumentSource`
- `_source`, `_extractor`
- `RunAsync()`, `ResolveLinkAsync()`

### 8.2 Praktik Kode

- `Nullable` diaktifkan pada seluruh project
- DI dipakai secara konsisten
- domain logic dipisah dari UI
- fail-soft handling dipakai untuk dokumen bermasalah
- komentar digunakan secukupnya untuk menjelaskan aturan bisnis atau keputusan penting

### 8.3 Pola Desain yang Terlihat

- `Dependency Injection`
- `Adapter` pada `GraphDocumentSource`
- `Strategy` ringan pada `ILatinRefiner`
- `Orchestrator Service` pada `ProcessingService`
- `Builder/Assembler` pada `ResultBuilder`

## 9. Konfigurasi Pengembangan

### 9.1 File Konfigurasi Utama

- `src/TrilingualChecker.Web/appsettings.json`
- `src/TrilingualChecker.Web/appsettings.Development.json`
- `src/TrilingualChecker.Web/Properties/launchSettings.json`
- `README.md`
- `NuGet.config`

### 9.2 Model Konfigurasi

Konfigurasi SharePoint yang diperlukan:

- `TenantId`
- `ClientId`
- `ClientSecret`
- `DriveId`
- `MasterlistItemId`
- `DocumentFolderItemId`
- `MasterlistSheet`
- `NTextCatProfilePath`

### 9.3 Praktik Saat Ini

- secret lokal menggunakan `dotnet user-secrets`
- placeholder disimpan di `appsettings.json`
- tidak ada file `.env`
- tidak ada `appsettings.Production.json`
- tidak ada template environment untuk tim

## 10. Pengujian

Project test memakai:

- `xunit`
- `Microsoft.NET.Test.Sdk`
- `coverlet.collector`

Jenis pengujian yang sudah tercakup:

- parsing dan matching document key
- language detection
- extraction
- masterlist loading
- recompute aturan `Trilingual`
- end-to-end run menggunakan fake source

Hasil validasi saat analisis ini:

```bash
dotnet test
```

Status:

- total test: `61`
- gagal: `0`
- lulus: `61`

## 11. Kekuatan Proyek

- struktur project jelas dan mudah dipahami
- domain logic terkonsentrasi di satu library yang testable
- integrasi eksternal dibungkus oleh abstraction
- alur UI sederhana dan sesuai tujuan tool internal
- ada human-in-the-loop review sebelum ekspor
- test domain cukup kuat untuk rule bisnis utama

## 12. Area Perbaikan

### 12.1 Operasional dan Produksi

- belum ada CI/CD pipeline
- belum ada deployment guide yang operasional
- belum ada Dockerfile atau packaging strategy
- belum ada health check, metrics, tracing, atau alerting
- belum ada rollback story

### 12.2 Keamanan

- masih ada warning vulnerability pada dependency saat restore/build
- secret production belum diarahkan ke secret manager seperti Key Vault
- auth masih bertumpu pada client secret, belum certificate-based

### 12.3 Arsitektur Runtime

- `JobManager` hanya menyimpan state di memori proses
- model ini rawan hilang bila app restart
- tidak cocok untuk multi-instance deployment tanpa redesign

### 12.4 Maintainability

- `ProcessingService` berpotensi membesar bila pipeline bertambah kompleks
- belum ada folder `docs`/arsitektur bawaan sebelum analisis ini
- belum ada dokumentasi keputusan arsitektur yang ringkas untuk developer baru

## 13. Rekomendasi Pengembangan Lanjutan

### Prioritas Tinggi

1. tambahkan pipeline CI/CD minimal: restore -> build -> test -> publish
2. upgrade dan audit dependency rentan
3. tambahkan dokumentasi deployment produksi
4. pindahkan secret production ke secret manager

### Prioritas Menengah

1. tambahkan `appsettings.Production.json` atau template konfigurasi produksi
2. tambahkan health checks dan structured logging
3. siapkan monitoring dan alerting
4. dokumentasikan prosedur publish dan rollback

### Prioritas Arsitektural

1. pertimbangkan persistence untuk status job
2. pecah pipeline `ProcessingService` menjadi komponen yang lebih kecil bila ruang lingkup bertambah
3. pertimbangkan background job service terpisah bila nanti aplikasi dipakai multi-user atau multi-instance

## 14. Kesimpulan

Repositori ini sudah memiliki fondasi domain yang baik untuk sebuah internal tool pengolahan dokumen berbasis SharePoint. Struktur kode, modularisasi, dan pengujian inti sudah cukup matang untuk pekerjaan lanjutan. Namun, readiness ke arah produksi masih perlu penguatan, khususnya pada dependency security, CI/CD, deployment, observability, dan persistence state untuk job batch.

## 15. Dokumen Pendamping

Untuk diagram arsitektur dan sequence flow, lihat:

- `docs/ARCHITECTURE-DIAGRAMS.md`
