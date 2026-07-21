# Diagram Arsitektur dan Sequence Flow

Dokumen ini melengkapi `docs/PROJECT-ANALYSIS.md` dengan representasi visual berbasis teks untuk membantu onboarding, review arsitektur, dan diskusi pengembangan lanjutan.

## 1. Arsitektur Tingkat Tinggi

```mermaid
flowchart LR
    U[User Browser] --> UI[Blazor Server UI]
    UI --> JM[JobManager]
    JM --> PS[ProcessingService]

    PS --> ML[MasterlistLoader]
    PS --> MT[Matcher]
    PS --> TX[TextExtractor]
    PS --> LD[LanguageDetector]
    PS --> RB[ResultBuilder]

    PS --> DS[IDocumentSource]
    DS --> GD[GraphDocumentSource]
    GD --> SP[SharePoint / OneDrive via Microsoft Graph]

    RB --> SUM[ProcessingSummary]
    SUM --> RV[Review Page]
    RV --> DL1[/download/masterlist]
    RV --> DL2[/download/report]
    DL1 --> OUT1[Auto-filled Workbook]
    DL2 --> OUT2[CSV Change Report]
```

## 2. Pembagian Layer

```text
+------------------------------+
| Presentation / Host          |
|------------------------------|
| TrilingualChecker.Web        |
| - Program.cs                 |
| - Home.razor                 |
| - Review.razor               |
| - JobManager                 |
+------------------------------+
              |
              v
+------------------------------+
| Domain / Application Core    |
|------------------------------|
| TrilingualChecker.Core       |
| - ProcessingService          |
| - LanguageDetector           |
| - Matcher                    |
| - MasterlistLoader           |
| - TextExtractor              |
| - ResultBuilder              |
+------------------------------+
              |
              v
+------------------------------+
| External Integration         |
|------------------------------|
| GraphDocumentSource          |
| Microsoft Graph              |
| SharePoint / OneDrive        |
+------------------------------+
```

## 3. Sequence Flow End-to-End

```mermaid
sequenceDiagram
    participant User
    participant Home as Home.razor
    participant JM as JobManager
    participant PS as ProcessingService
    participant DS as IDocumentSource
    participant ML as MasterlistLoader
    participant MT as Matcher
    participant TX as TextExtractor
    participant LD as LanguageDetector
    participant Review as Review.razor

    User->>Home: Klik "Start processing"
    Home->>JM: Start()
    JM->>PS: RunAsync(progress, token)

    PS->>DS: OpenMasterlistAsync()
    DS-->>PS: Stream masterlist
    PS->>ML: Load(buffered, sheet)
    ML-->>PS: MasterlistData

    loop Untuk setiap row aktif
        PS->>DS: ResolveLinkAsync(link)
        DS-->>PS: ResolvedFile? / null
    end

    PS->>DS: CrawlAsync()
    DS-->>PS: SourceFile stream
    PS->>MT: MatchCrawl(needCrawl, crawled)
    MT-->>PS: Match report

    loop Untuk setiap work unit
        PS->>DS: DownloadAsync(file)
        DS-->>PS: Stream file
        PS->>TX: Extract(stream, fileName)
        TX-->>PS: ExtractedText
        PS->>LD: Analyze(text, status)
        LD-->>PS: LangResult
    end

    PS->>LD: Aggregate(parts)
    LD-->>PS: Aggregated LangResult
    PS->>PS: ResultBuilder.Build(...)
    PS-->>JM: ProcessingSummary
    JM-->>Home: Progress + Completed state

    User->>Review: Buka halaman review
    Review->>JM: Ambil Summary
    JM-->>Review: Documents + metrics
    User->>Review: Ubah nilai final bila perlu
    Review->>JM: ApplyReviewEdit(doc)
    JM-->>Review: Trilingual recomputed
```

## 4. Sequence Flow Bootstrap Aplikasi

```mermaid
sequenceDiagram
    participant Host as Program.cs
    participant DI as ServiceCollection
    participant CFG as Configuration
    participant Opt as SharePointOptions
    participant App as WebApplication

    Host->>DI: AddRazorComponents()
    Host->>CFG: GetSection("SharePoint")
    CFG-->>Host: Config values
    Host->>DI: Configure<SharePointOptions>()
    Host->>DI: AddSingleton<IDocumentSource>()
    Host->>DI: AddSingleton<ITextExtractor>()
    Host->>DI: AddSingleton<LanguageDetector>()
    Host->>DI: AddSingleton<JobManager>()
    Host->>App: Build()
    Host->>App: MapRazorComponents<App>()
    Host->>App: MapGet(/download/masterlist)
    Host->>App: MapGet(/download/report)
```

## 5. Sequence Flow Review dan Export

```mermaid
sequenceDiagram
    participant User
    participant Review as Review.razor
    participant JM as JobManager
    participant RB as ResultBuilder
    participant API as Download Endpoint
    participant EX as ExcelExporter / CsvReporter

    User->>Review: Buka /review
    Review->>JM: Summary
    JM-->>Review: ProcessingSummary

    alt User mengubah nilai final
        User->>Review: Set final column state
        Review->>JM: ApplyReviewEdit(doc)
        JM->>RB: RecomputeTrilingual(doc)
        RB-->>JM: Document updated
        JM-->>Review: UI refresh
    end

    alt Download masterlist
        User->>API: GET /download/masterlist
        API->>JM: Summary + Options
        API->>EX: Export(masterlistBytes, documents, sheet)
        EX-->>API: XLSX bytes
        API-->>User: File download
    end

    alt Download report
        User->>API: GET /download/report
        API->>JM: Summary
        API->>EX: Write(documents)
        EX-->>API: CSV content
        API-->>User: File download
    end
```

## 6. Data Flow Dokumen

```text
SharePoint Masterlist.xlsx
    -> OpenMasterlistAsync()
    -> buffer stream
    -> MasterlistLoader
    -> ActiveRows

ActiveRows
    -> resolve via Link
    -> fallback to crawl

SharePoint Document Folder
    -> CrawlAsync()
    -> SourceFile[]
    -> Matcher
    -> WorkUnit[]

WorkUnit
    -> DownloadAsync()
    -> TextExtractor
    -> LanguageDetector
    -> ResultBuilder
    -> DocumentResult[]

DocumentResult[]
    -> Review UI
    -> ExcelExporter / CsvReporter
    -> downloadable output
```

## 7. Komponen dan Tanggung Jawab

| Komponen | Peran |
|---|---|
| `Program.cs` | Composition root, DI, middleware, endpoint download |
| `Home.razor` | Start/cancel job, tampilkan progress dan summary |
| `Review.razor` | Review hasil, filter row bermasalah, edit final state |
| `JobManager` | Menjaga state job dan progress dalam memori |
| `ProcessingService` | Orkestrasi pipeline end-to-end |
| `GraphDocumentSource` | Adapter Graph ke SharePoint/OneDrive |
| `MasterlistLoader` | Parsing dan normalisasi sheet `Documents` |
| `Matcher` | Matching row masterlist ke file hasil crawl |
| `TextExtractor` | Ekstraksi teks lintas format dokumen |
| `LanguageDetector` | Deteksi ID/EN/ZH dan agregasi hasil |
| `ResultBuilder` | Bangun hasil final dan recompute `Trilingual` |
| `ExcelExporter` | Buat workbook hasil |
| `CsvReporter` | Buat laporan perubahan dalam CSV |

## 8. Titik Risiko Arsitektural

### 8.1 State Job In-Memory

`JobManager` menyimpan state job di memori proses:

- aman untuk tool internal single-instance
- tidak tahan restart
- tidak cocok untuk skenario scale-out tanpa redesign

### 8.2 Background Work Masih Menempel Pada Web Host

Batch dipicu dari web host yang sama:

- sederhana untuk implementasi awal
- namun bila workload membesar, worker service terpisah akan lebih aman

### 8.3 Belum Ada Persistence dan Retry Orchestration Tingkat Sistem

Retry Graph dan throttling disinggung di spesifikasi, tetapi belum terlihat sebagai lapisan orchestration terpisah pada repo saat ini.

## 9. Arah Evolusi Arsitektur

Untuk kebutuhan yang lebih besar, arsitektur dapat berkembang menjadi:

```text
Browser
  -> Web App
  -> Job API / Queue
  -> Background Worker
  -> Result Store / Cache
  -> Monitoring + Alerting
  -> SharePoint / Graph
```

Kapan perlu dilakukan:

- banyak user bersamaan
- job berjalan lama dan harus tahan restart
- deployment multi-instance
- perlu audit trail dan retry terpusat

## 10. Dokumen Terkait

- `docs/PROJECT-ANALYSIS.md`
- `README.md`
- `SPEC-dotnet-web-v2.md`
