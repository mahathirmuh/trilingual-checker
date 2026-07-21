# Stack Observability Lokal

Dokumen ini menjelaskan cara menjalankan stack observability lokal untuk `Trilingual Checker` menggunakan Docker Compose. Fokusnya adalah membuat telemetry dan log yang sudah dipasang di aplikasi dapat langsung diamati melalui OpenTelemetry Collector, Prometheus, Tempo, Loki, Promtail, dan Grafana.

## 1. Komponen

Stack lokal ini terdiri dari:

- `OpenTelemetry Collector`
  - menerima OTLP dari aplikasi
  - meneruskan trace ke Tempo
  - mengekspor metrics ke endpoint Prometheus exporter
- `Prometheus`
  - melakukan scrape ke metrics endpoint milik collector
- `Tempo`
  - menyimpan trace OpenTelemetry
- `Loki`
  - menyimpan log aplikasi yang dikirim dari Promtail
- `Promtail`
  - membaca file log Serilog dari host lalu mengirimkannya ke Loki
- `Grafana`
  - menampilkan datasource Prometheus, Tempo, dan Loki yang sudah diprovision otomatis
  - memuat dashboard observability awal secara otomatis

## 2. File Yang Ditambahkan

- `docker-compose.observability.yml`
- `ops/observability/otel-collector-config.yaml`
- `ops/observability/prometheus.yml`
- `ops/observability/prometheus-alerts.yml`
- `ops/observability/tempo.yaml`
- `ops/observability/loki-config.yaml`
- `ops/observability/promtail-config.yaml`
- `ops/observability/grafana/provisioning/datasources/datasources.yml`
- `ops/observability/grafana/provisioning/dashboards/dashboards.yml`
- `ops/observability/grafana/provisioning/dashboards/json/trilingual-checker-overview.json`

## 3. Prasyarat

- Docker Desktop aktif
- port berikut tersedia di host:
  - `3000` untuk Grafana
  - `9090` untuk Prometheus
  - `3200` untuk Tempo
- `3100` untuk Loki
  - `4317` untuk OTLP gRPC
  - `4318` untuk OTLP HTTP
  - `9464` untuk Prometheus exporter dari collector

## 4. Jalankan Stack

Dari root repo:

```bash
docker compose -f docker-compose.observability.yml up -d
```

Untuk melihat status container:

```bash
docker compose -f docker-compose.observability.yml ps
```

Untuk menghentikan stack:

```bash
docker compose -f docker-compose.observability.yml down
```

Jika ingin menghapus volume data lokal:

```bash
docker compose -f docker-compose.observability.yml down -v
```

## 5. Hubungkan Aplikasi Ke Collector

Karena aplikasi `.NET` berjalan di host lokal dan bukan di dalam container, endpoint OTLP yang dipakai aplikasi harus mengarah ke host loopback:

```bash
dotnet user-secrets set "OpenTelemetry:OtlpEndpoint" "http://localhost:4317" --project src/TrilingualChecker.Web
```

Alternatif dengan environment variable PowerShell:

```powershell
$env:OpenTelemetry__OtlpEndpoint = "http://localhost:4317"
dotnet run --project src/TrilingualChecker.Web
```

Jika Anda menjalankan aplikasi di container terpisah yang berada pada network Docker yang sama, endpoint bisa diganti menjadi:

```text
http://otel-collector:4317
```

## 6. Jalankan Aplikasi

Setelah collector aktif:

```bash
dotnet run --project src/TrilingualChecker.Web
```

Telemetry yang dihasilkan aplikasi akan mengalir seperti ini:

```text
TrilingualChecker.Web
  -> OTLP
  -> OpenTelemetry Collector
     -> Prometheus exporter
     -> Tempo
  -> Grafana
```

## 7. Akses UI

- Grafana: `http://localhost:3000`
  - username: `admin`
  - password: `admin`
- Prometheus: `http://localhost:9090`
- Tempo API: `http://localhost:3200`

Datasource Grafana diprovision otomatis:

- `Prometheus`
- `Tempo`
- `Loki`

Dashboard yang diprovision otomatis:

- `Trilingual Checker Overview`

## 8. Verifikasi Dasar

### 8.1 Verifikasi Aplikasi

- buka `GET /health/live`
- buka `GET /metrics`
- jalankan satu job dari UI bila konfigurasi SharePoint tersedia

### 8.2 Verifikasi Collector

Pastikan port OTLP hidup:

```bash
docker compose -f docker-compose.observability.yml logs otel-collector
```

### 8.3 Verifikasi Metrics

Di Prometheus, cek target scrape:

- buka `http://localhost:9090/targets`
- pastikan target `otel-collector:9464` berstatus `UP`

Contoh query awal:

```text
trilingual_checker_jobs_started_total
trilingual_checker_jobs_completed_total
trilingual_checker_documents_processed_total
```

### 8.4 Verifikasi Traces

Di Grafana:

1. buka menu Explore
2. pilih datasource `Tempo`
3. cari trace berdasarkan service name `TrilingualChecker.Web`

Trace internal job memakai source:

- `TrilingualChecker.JobManager`

### 8.5 Verifikasi Logs

Pastikan aplikasi menghasilkan file log Serilog:

- `src/TrilingualChecker.Web/logs/trilingual-checker-*.ndjson`

Lalu cek:

```bash
docker compose -f docker-compose.observability.yml logs promtail
```

Di Grafana:

1. buka dashboard `Trilingual Checker Overview`
2. lihat panel `Application Logs`
3. atau buka Explore dan pilih datasource `Loki`

### 8.6 Verifikasi Alert Rules

Di Prometheus:

- buka `http://localhost:9090/rules`
- pastikan grup `trilingual-checker-alerts` muncul

Alert baseline yang disediakan:

- `TrilingualCheckerJobFailuresDetected`
- `TrilingualCheckerJobRunningTooLong`
- `TrilingualCheckerNoRecentCompletions`

## 9. Catatan Penting

- Endpoint `/metrics` pada aplikasi tetap disediakan sebagai snapshot JSON ringan untuk inspeksi cepat.
- Stack Docker ini sekarang mencakup metrics, traces, dan log aggregation dasar.
- Log dikirim melalui file sink Serilog ke folder `src/TrilingualChecker.Web/logs`, lalu dibaca Promtail dan dikirim ke Loki.
- Untuk environment production, pertimbangkan memindahkan log shipping ke agent yang lebih terkontrol seperti `Grafana Alloy` atau pipeline log collector terpusat.

## 10. Troubleshooting

### Aplikasi tidak mengirim telemetry

- pastikan `OpenTelemetry:OtlpEndpoint` terisi `http://localhost:4317`
- pastikan container `otel-collector` berstatus `Up`
- cek log aplikasi dan collector

### Metrics belum muncul di Grafana

- cek `http://localhost:9090/targets`
- cek apakah query metrics sudah menghasilkan data
- pastikan job aplikasi pernah menghasilkan aktivitas

### Trace belum muncul di Tempo

- cek log `otel-collector`
- cek log `tempo`
- pastikan endpoint OTLP aplikasi tidak kosong

### Log belum muncul di Loki/Grafana

- pastikan folder `src/TrilingualChecker.Web/logs` berisi file `.ndjson`
- cek `docker compose -f docker-compose.observability.yml logs promtail`
- cek datasource `Loki` di Grafana
- pastikan query Loki memakai label `job="trilingual-checker"`

## 11. Langkah Berikutnya

Setelah stack ini stabil, peningkatan yang disarankan:

- tambah alertmanager atau Grafana contact points untuk notifikasi nyata
- tambahkan dashboard yang lebih detail untuk health, HTTP latency, dan Graph dependency behavior
- siapkan contoh `OpenTelemetry Collector` dan `Grafana Alloy` untuk environment production
- tambahkan retention policy dan backup strategy untuk Tempo, Loki, dan Prometheus
