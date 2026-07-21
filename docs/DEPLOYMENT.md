# Panduan Deployment Dasar

Dokumen ini menyediakan baseline deployment untuk `Trilingual Checker` setelah penambahan pipeline CI/CD dan template konfigurasi produksi. Target akhir hosting masih bisa dipilih sesuai environment, tetapi langkah di bawah cukup untuk release internal yang konsisten.

## 1. Tujuan

Panduan ini membantu tim untuk:

- menghasilkan artefak rilis dari pipeline CI
- menyiapkan konfigurasi produksi dengan aman
- menjalankan aplikasi pada host target
- memverifikasi hasil deployment
- melakukan rollback sederhana bila diperlukan

## 2. Artefak yang Digunakan

Artefak release dihasilkan oleh workflow CI:

- workflow: `.github/workflows/ci.yml`
- artifact name: `trilingual-checker-web-release`

Isi artefak berasal dari:

```bash
dotnet publish .\src\TrilingualChecker.Web\TrilingualChecker.Web.csproj --configuration Release --output .\artifacts\publish /p:UseAppHost=false
```

## 3. Konfigurasi Produksi

Gunakan file contoh berikut sebagai referensi:

- `src/TrilingualChecker.Web/appsettings.Production.example.json`

Parameter yang wajib disiapkan:

- `SharePoint:TenantId`
- `SharePoint:ClientId`
- `SharePoint:ClientSecret`
- `SharePoint:DriveId`
- `SharePoint:MasterlistItemId`
- `SharePoint:DocumentFolderItemId`
- `SharePoint:MasterlistSheet`
- `SharePoint:NTextCatProfilePath` bila dipakai
- `OpenTelemetry:ServiceName`
- `OpenTelemetry:OtlpEndpoint` bila telemetry akan dikirim ke collector
- `Serilog:UseCompactJsonConsole` untuk output log terstruktur di environment produksi

Rekomendasi keamanan:

- jangan commit `appsettings.Production.json`
- simpan secret di secret manager atau environment variables
- gunakan HTTPS
- batasi akses ke host dan output file hasil ekspor
- kirim telemetry ke collector internal yang diamankan, bukan endpoint publik tanpa proteksi

## 4. Opsi Deployment

Karena target environment belum ditetapkan, dua opsi baseline yang paling realistis adalah:

### Opsi A - Windows Server + IIS

Cocok bila tim sudah memiliki server Windows dan praktik hosting ASP.NET Core standar.

Langkah ringkas:

1. install .NET Hosting Bundle yang sesuai
2. siapkan site atau application pool baru di IIS
3. ekstrak artifact publish ke folder target
4. sediakan `appsettings.Production.json` atau environment variables
5. pastikan binding HTTPS aktif
6. restart site lalu lakukan verifikasi

### Opsi B - Windows Server + Service/Reverse Proxy

Cocok untuk host internal yang lebih sederhana atau non-IIS.

Langkah ringkas:

1. ekstrak artifact publish ke folder target
2. sediakan konfigurasi produksi
3. jalankan aplikasi sebagai service wrapper atau proses terkontrol
4. letakkan reverse proxy di depan aplikasi bila perlu
5. aktifkan HTTPS pada reverse proxy

## 5. Langkah Deployment Manual

### 5.1 Ambil Artifact

1. buka hasil workflow CI
2. unduh artifact `trilingual-checker-web-release`
3. ekstrak ke direktori deployment target

### 5.2 Siapkan Konfigurasi

Pilih salah satu pendekatan:

- environment variables
- secret manager
- file `appsettings.Production.json` yang tidak di-commit

Jika memakai file lokal, buat dari template:

```bash
Copy-Item .\src\TrilingualChecker.Web\appsettings.Production.example.json .\src\TrilingualChecker.Web\appsettings.Production.json
```

Lalu ganti placeholder dengan nilai environment sebenarnya.

### 5.3 Jalankan Aplikasi

Contoh verifikasi lokal sebelum deployment penuh:

```bash
dotnet run --project src/TrilingualChecker.Web --environment Production
```

Untuk hasil publish:

```bash
dotnet .\TrilingualChecker.Web.dll
```

## 6. Checklist Verifikasi Pasca Deploy

- aplikasi bisa start tanpa error konfigurasi
- halaman utama dapat diakses
- HTTPS aktif
- `GET /health/live` mengembalikan status `Healthy`
- `GET /health/ready` mengembalikan status sehat bila konfigurasi SharePoint lengkap dan probe konektivitas Graph berhasil
- `GET /metrics` mengembalikan snapshot JSON metrik aplikasi
- log stdout/stderr menampilkan event Serilog dengan format yang sesuai environment
- bila `OpenTelemetry:OtlpEndpoint` diisi, collector menerima metrics dan traces aplikasi
- job dapat dimulai
- progress muncul normal
- halaman review dapat dibuka
- endpoint download menghasilkan file
- log tidak membocorkan secret

## 7. Checklist Rollback Sederhana

Jika deployment gagal:

1. hentikan instance aplikasi yang baru
2. kembalikan folder publish sebelumnya
3. pastikan file konfigurasi yang benar masih tersedia
4. start ulang aplikasi atau site
5. verifikasi halaman utama dan flow dasar

## 8. Operasional yang Disarankan

Untuk peningkatan berikutnya:

- tambahkan health checks
- tambahkan structured logging
- tambahkan monitoring dan alerting
- dokumentasikan retention output dan log
- evaluasi certificate-based auth untuk Graph

## 9. Dokumen Terkait

- `README.md`
- `docs/PROJECT-ANALYSIS.md`
- `docs/IMPLEMENTATION-CHECKLIST.md`
- `docs/TECHNICAL-BACKLOG.md`
- `docs/OBSERVABILITY-STACK.md`
- `docker-compose.observability.yml`
- `src/TrilingualChecker.Web/appsettings.Production.example.json`
