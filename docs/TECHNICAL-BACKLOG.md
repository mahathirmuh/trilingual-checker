# Backlog Teknis Pengembangan

Dokumen ini menyusun backlog teknis yang dapat dipakai sebagai dasar sprint internal, technical debt planning, dan roadmap hardening aplikasi.

## 1. Cara Membaca Backlog

Setiap item backlog disusun dengan elemen berikut:

- `Prioritas`: `P1`, `P2`, atau `P3`
- `Area`: domain utama pekerjaan
- `Tujuan`: hasil yang ingin dicapai
- `Deliverable`: keluaran konkret
- `Dependensi`: pekerjaan yang sebaiknya selesai lebih dulu

## 2. Epic P1 - Security dan Dependency Hygiene

### BK-001 - Audit dependency rentan

- Prioritas: `P1`
- Area: `Security`
- Tujuan: menghapus atau mengurangi warning paket rentan yang muncul saat restore/build
- Deliverable:
  - daftar dependency rentan
  - keputusan versi target
  - catatan kompatibilitas
- Dependensi: tidak ada

### BK-002 - Upgrade dependency inti dan verifikasi kompatibilitas

- Prioritas: `P1`
- Area: `Security`
- Tujuan: meng-upgrade paket yang menghasilkan warning tanpa merusak pipeline
- Deliverable:
  - update file `.csproj`
  - bukti `dotnet build` dan `dotnet test` hijau
  - ringkasan perubahan
- Dependensi: `BK-001`

### BK-003 - Standarisasi secret management produksi

- Prioritas: `P1`
- Area: `Security`
- Tujuan: memastikan secret tidak dikelola manual atau tersimpan tidak aman
- Deliverable:
  - keputusan secret manager
  - panduan setup secret
  - template konfigurasi aman
- Dependensi: tidak ada

### BK-004 - Evaluasi certificate-based auth

- Prioritas: `P1`
- Area: `Security`
- Tujuan: mengurangi ketergantungan pada client secret jangka panjang
- Deliverable:
  - analisis perbandingan client secret vs certificate
  - rencana migrasi bila layak
- Dependensi: `BK-003`

## 3. Epic P1 - CI/CD dan Quality Gate

### BK-005 - Pipeline CI baseline

- Prioritas: `P1`
- Area: `DevOps`
- Tujuan: membuat quality gate otomatis untuk setiap perubahan kode
- Deliverable:
  - pipeline `restore -> build -> test`
  - cache dependency
  - artefak hasil publish
- Dependensi: tidak ada

### BK-006 - Pull request validation policy

- Prioritas: `P1`
- Area: `DevOps`
- Tujuan: memastikan merge hanya terjadi setelah validasi berhasil
- Deliverable:
  - aturan branch protection atau policy review
  - dokumentasi workflow merge
- Dependensi: `BK-005`

### BK-007 - Release checklist internal

- Prioritas: `P1`
- Area: `DevOps`
- Tujuan: mengurangi risiko rilis manual yang tidak konsisten
- Deliverable:
  - checklist release
  - changelog template
  - post-release verification list
- Dependensi: `BK-005`

## 4. Epic P2 - Deployment dan Operasional

### BK-008 - Tentukan target deployment resmi

- Prioritas: `P2`
- Area: `Deployment`
- Tujuan: menetapkan cara aplikasi akan dijalankan di environment produksi
- Deliverable:
  - keputusan target deploy, misalnya IIS, Windows Service, atau container
  - kebutuhan host dan network
- Dependensi: `BK-005`

### BK-009 - Dokumentasi deployment end-to-end

- Prioritas: `P2`
- Area: `Deployment`
- Tujuan: membuat proses deploy dapat direplikasi oleh anggota tim lain
- Deliverable:
  - langkah `publish`
  - langkah konfigurasi host
  - langkah rollback
- Dependensi: `BK-008`

### BK-010 - Template konfigurasi produksi

- Prioritas: `P2`
- Area: `Configuration`
- Tujuan: menstandarkan key konfigurasi yang diperlukan untuk berbagai environment
- Deliverable:
  - file template produksi non-secret
  - panduan pengisian konfigurasi
- Dependensi: `BK-003`

## 5. Epic P2 - Observability dan Reliability

### BK-011 - Structured logging

- Prioritas: `P2`
- Area: `Observability`
- Tujuan: memudahkan investigasi masalah runtime
- Deliverable:
  - logger terstruktur
  - correlation data dasar untuk job
  - event log penting
- Dependensi: tidak ada

### BK-012 - Health checks

- Prioritas: `P2`
- Area: `Observability`
- Tujuan: menyediakan endpoint kesehatan aplikasi
- Deliverable:
  - readiness check
  - liveness check
  - dokumentasi pemakaian
- Dependensi: tidak ada

### BK-013 - Metrics dan alerting

- Prioritas: `P2`
- Area: `Observability`
- Tujuan: mengetahui performa dan gangguan tanpa inspeksi manual
- Deliverable:
  - definisi metrik inti
  - dashboard awal
  - rule alerting
- Dependensi: `BK-011`, `BK-012`

## 6. Epic P2 - Testing dan Stabilitas

### BK-014 - Smoke test startup web

- Prioritas: `P2`
- Area: `Testing`
- Tujuan: memastikan host web tetap bisa start setelah perubahan konfigurasi/dependency
- Deliverable:
  - test atau prosedur smoke test startup
- Dependensi: `BK-005`

### BK-015 - Test untuk skenario error integrasi Graph

- Prioritas: `P2`
- Area: `Testing`
- Tujuan: memperkuat perilaku sistem saat link resolve/crawl/download gagal
- Deliverable:
  - test tambahan untuk fake source/error mode
  - validasi fail-soft behavior
- Dependensi: tidak ada

## 7. Epic P3 - Evolusi Arsitektur

### BK-016 - Audit batasan `JobManager`

- Prioritas: `P3`
- Area: `Architecture`
- Tujuan: memastikan keterbatasan model in-memory terdokumentasi dengan baik
- Deliverable:
  - decision note tentang batasan single-instance dan single-job
  - daftar risiko saat restart atau scale-out
- Dependensi: tidak ada

### BK-017 - Refactor `ProcessingService`

- Prioritas: `P3`
- Area: `Architecture`
- Tujuan: menurunkan kompleksitas orchestration ketika fitur bertambah
- Deliverable:
  - pembagian sub-service atau pipeline stages
  - test yang tetap hijau
- Dependensi: `BK-015`

### BK-018 - Evaluasi worker terpisah

- Prioritas: `P3`
- Area: `Architecture`
- Tujuan: menyiapkan jalur migrasi ke arsitektur yang tahan scale-out
- Deliverable:
  - RFC kecil
  - opsi queue/persistence/result store
  - kriteria kapan migrasi perlu dilakukan
- Dependensi: `BK-016`

## 8. Saran Urutan Sprint

### Sprint 1

- `BK-001`
- `BK-002`
- `BK-005`

Outcome:

- dependency lebih aman
- quality gate otomatis sudah aktif

### Sprint 2

- `BK-003`
- `BK-008`
- `BK-009`
- `BK-010`

Outcome:

- deployment dan konfigurasi lebih siap dipindahkan ke environment lain

### Sprint 3

- `BK-011`
- `BK-012`
- `BK-013`
- `BK-014`

Outcome:

- aplikasi lebih mudah dipantau dan dioperasikan

### Sprint 4

- `BK-015`
- `BK-016`
- `BK-017`
- `BK-018`

Outcome:

- sistem lebih siap untuk pertumbuhan fitur dan beban kerja

## 9. Definisi Selesai Umum

Sebuah item backlog dianggap selesai bila:

- implementasi sudah ada di repo
- dokumentasi pendukung diperbarui
- `dotnet build` dan `dotnet test` lulus
- tidak ada error lint/diagnostics baru yang diperkenalkan
- perubahan dapat dipahami dan direplikasi oleh anggota tim lain

## 10. Catatan Eksekusi

- backlog ini sengaja berfokus pada hardening, bukan fitur bisnis baru
- jika nantinya muncul kebutuhan multi-tenant, multi-instance, atau audit trail formal, backlog arsitektur perlu diprioritaskan ulang
- setiap item P1 sebaiknya diproses sebelum ekspansi fitur besar berikutnya
