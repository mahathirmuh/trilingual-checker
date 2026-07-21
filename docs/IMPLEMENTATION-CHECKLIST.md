# Checklist Implementasi Prioritas

Dokumen ini mengubah hasil analisis proyek menjadi daftar kerja yang bisa dieksekusi bertahap. Fokus utamanya adalah meningkatkan keamanan, keandalan operasional, kesiapan deploy, dan maintainability.

## 1. Prinsip Eksekusi

- jalankan dari prioritas tertinggi ke terendah
- pastikan setiap perubahan melewati `build`, `test`, dan review dokumentasi
- hindari perubahan besar sekaligus pada pipeline inti tanpa baseline test
- utamakan keamanan dependency dan automation sebelum scale-up arsitektur

## 2. Checklist Prioritas Tinggi

### 2.1 Amankan Dependency dan Supply Chain

- [ ] audit seluruh paket NuGet yang menghasilkan warning `NU1902` dan `NU1903`
- [ ] identifikasi versi aman terbaru untuk `BouncyCastle.Cryptography`
- [ ] identifikasi versi aman terbaru untuk `SixLabors.ImageSharp`
- [ ] identifikasi versi aman terbaru untuk `System.Security.Cryptography.Xml`
- [ ] upgrade dependency pada `Core`, `Web`, dan `Tests`
- [ ] jalankan `dotnet restore`, `dotnet build`, dan `dotnet test`
- [ ] dokumentasikan perubahan versi dan potensi breaking change

Kriteria selesai:

- warning vulnerability berkurang signifikan atau hilang
- test tetap lulus
- perubahan versi terdokumentasi

### 2.2 Bangun CI/CD Minimal

- [ ] pilih platform pipeline, misalnya GitHub Actions atau Azure DevOps
- [ ] buat pipeline dengan tahap `restore -> build -> test -> publish`
- [ ] tambahkan cache dependency agar build lebih efisien
- [ ] pastikan pipeline gagal bila test gagal
- [ ] simpan artefak publish untuk inspeksi/release
- [ ] tambahkan badge status pipeline ke `README.md`

Kriteria selesai:

- setiap push/pull request memicu validasi otomatis
- hasil build dan test terlihat jelas pada pipeline
- artefak publish tersedia untuk tahap deploy

### 2.3 Rapikan Konfigurasi Produksi

- [ ] buat template konfigurasi non-secret, misalnya `appsettings.Production.example.json`
- [ ] dokumentasikan semua key konfigurasi yang wajib diisi
- [ ] pindahkan secret produksi ke secret manager
- [ ] evaluasi migrasi dari client secret ke certificate-based auth
- [ ] dokumentasikan prosedur rotasi secret atau sertifikat

Kriteria selesai:

- tim memiliki template konfigurasi yang aman
- tidak ada secret yang perlu dimasukkan manual ke file repo
- proses setup environment baru menjadi terstandar

## 3. Checklist Prioritas Menengah

### 3.1 Tambahkan Observability

- [ ] tambahkan `health checks` untuk readiness/liveness dasar
- [ ] tambahkan structured logging dengan enrichment konteks job
- [ ] log event penting: start job, cancel job, fail job, selesai export
- [ ] definisikan metrik dasar: jumlah job, durasi job, error count, document processed count
- [ ] tentukan integrasi monitoring dan alerting, misalnya Prometheus/Grafana atau Application Insights

Kriteria selesai:

- ada visibilitas status aplikasi tanpa membaca log mentah
- failure lebih mudah didiagnosis
- tim bisa mendeteksi regresi runtime lebih cepat

### 3.2 Dokumentasikan Deployment

- [ ] putuskan target deploy utama: IIS, Windows Service, VM, atau container
- [ ] tambahkan panduan `dotnet publish`
- [ ] dokumentasikan kebutuhan host: .NET runtime, HTTPS, reverse proxy, secret source
- [ ] dokumentasikan prosedur restart, rollback, dan update
- [ ] buat checklist pre-production dan post-deployment verification

Kriteria selesai:

- deployment tidak lagi bergantung pada pengetahuan individual
- environment baru dapat disiapkan langkah demi langkah

### 3.3 Perkuat Pengujian

- [ ] pertahankan baseline `dotnet test` pada setiap perubahan
- [ ] tambahkan test terfokus untuk kasus yang timbul dari upgrade dependency
- [ ] tambah test untuk skenario error Graph atau throttling bila implementasinya diperluas
- [ ] pertimbangkan smoke test untuk startup host web

Kriteria selesai:

- perubahan operasional lebih aman
- regresi pipeline utama dapat dideteksi lebih dini

## 4. Checklist Prioritas Arsitektural

### 4.1 Hardening `JobManager`

- [ ] definisikan batasan resmi penggunaan saat ini: single-instance, single-job
- [ ] dokumentasikan risiko kehilangan state saat restart
- [ ] tambah job identifier yang lebih eksplisit bila dibutuhkan lintas halaman
- [ ] pertimbangkan persistence job summary jika hasil perlu bertahan setelah restart

Kriteria selesai:

- batasan sistem dipahami jelas
- keputusan arsitektural berikutnya didasarkan pada kebutuhan nyata

### 4.2 Refactor Pipeline Processing

- [ ] pecah tahap `ProcessingService` menjadi unit yang lebih kecil bila fitur bertambah
- [ ] pisahkan concern `resolve`, `crawl`, `analyze`, dan `assemble`
- [ ] pertahankan API publik sederhana untuk orchestration
- [ ] jaga agar setiap subkomponen tetap mudah diuji

Kriteria selesai:

- kompleksitas `ProcessingService` menurun
- perubahan pipeline masa depan lebih aman

### 4.3 Siapkan Evolusi ke Worker Terpisah

- [ ] evaluasi kebutuhan background worker terpisah dari web host
- [ ] identifikasi kapan scale-out mulai dibutuhkan
- [ ] tentukan kebutuhan queue, persistence, dan result store bila multi-instance
- [ ] susun RFC kecil sebelum melakukan perubahan arsitektur besar

Kriteria selesai:

- ada jalur evolusi yang jelas bila penggunaan meningkat

## 5. Checklist Operasional dan Keamanan

### 5.1 Hardening Dasar

- [ ] review ulang permission Graph agar tetap least-privilege
- [ ] audit logging agar tidak membocorkan secret atau isi sensitif dokumen
- [ ] definisikan retention policy untuk log dan output hasil
- [ ] dokumentasikan siapa yang boleh menjalankan batch dan mengakses output

### 5.2 Kontrol Rilis

- [ ] gunakan branch policy atau pull request review
- [ ] wajibkan status CI hijau sebelum merge
- [ ] buat changelog atau release note sederhana untuk tiap rilis internal

## 6. Urutan Eksekusi yang Disarankan

### Fase 1

- amankan dependency
- bangun CI/CD minimal
- tambahkan template konfigurasi produksi

### Fase 2

- dokumentasikan deployment
- tambahkan observability dasar
- perkuat logging dan health checks

### Fase 3

- evaluasi persistence job
- refactor `ProcessingService` bila dibutuhkan
- susun rencana worker terpisah jika skala penggunaan meningkat

## 7. Perintah Validasi Dasar

Gunakan perintah berikut setelah perubahan teknis:

```bash
dotnet restore
dotnet build
dotnet test
```

Jika ada perubahan startup atau deploy:

```bash
dotnet run --project src/TrilingualChecker.Web
```

## 8. Outcome yang Diharapkan

Setelah checklist ini dikerjakan, proyek diharapkan:

- lebih aman dari sisi dependency dan secret handling
- memiliki quality gate otomatis
- lebih mudah di-deploy dan dioperasikan
- lebih mudah dipantau saat terjadi gangguan
- lebih siap berkembang dari internal tool menjadi layanan yang lebih stabil
