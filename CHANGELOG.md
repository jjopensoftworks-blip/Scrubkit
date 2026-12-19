# Changelog

<!--
One section per release, newest first. Each header shows a Stable/Pre-release badge, the
tag, and the date, then changes grouped as Features / Bug Fixes / Maintenance so readers
can tell at a glance whether a release adds things or just fixes them. Versions are cut
from Git tags via MinVer.
-->

## 2.8.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v2.8.0` &nbsp;·&nbsp; 📅 2026-12-19

&nbsp;

---

Single-File & Stream Semantic Kernel Sinks, `Scrubkit.Exporters.ShreePdf`, and Parallel Hash-Verified Delta Scanning — Added `Scrubkit.Exporters.ShreePdf` (`.SaveAsRedactedPdf(...)`), `ImportFileAsync` single-file and zero-disk `Stream` ingestion in `Scrubkit.Extensions.SemanticKernel`, and bounded parallelism + `ReadOptions.VerifyHashOnTimestampChange` (`--verify-hash`) in `FolderScrubber.ReadChangesAsync`.

### 🚀 Features
- **Redacted Vector PDF Exporter (`Scrubkit.Exporters.ShreePdf`)**: New exporter add-on (included in `Scrubkit.All`) providing one-line `.SaveAsRedactedPdf(...)` export from `FileRecord` tables, single documents, and RAG `Chunk` collections into themed, accessible vector PDFs via `ShreePdf`.
- **Single-File & Stream Semantic Kernel Ingestion (`ImportFileAsync`)**: Added `ImportFileAsync(string)` and `ImportFileAsync(Stream, string)` on both `ISemanticTextMemory` and `IVectorStoreRecordCollection<TKey, TRecord>` for one-call web upload and cloud blob RAG ingestion.
- **Parallel & Hash-Verified Incremental Scans (`ReadChangesAsync` & `VerifyHashOnTimestampChange`)**: Upgraded `FolderScrubber.ReadChangesAsync` with bounded parallelism (`MaxDegreeOfParallelism`) while preserving enumeration order, and added `ReadOptions.VerifyHashOnTimestampChange` (`--verify-hash` in `Scrubkit.Tool`) to skip re-extracting unchanged files whose timestamps changed (e.g. after `git checkout`).

## 2.7.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v2.7.0` &nbsp;·&nbsp; 📅 2026-12-14

&nbsp;

---

Zero-Disk In-Memory Stream Extraction, Full Add-On Structure Parity & SARIF 2.1.0 Reports — Added `IStreamFileExtractor` for 100% memory-only stream ingestion, `IStructuredFileExtractor` bringing Markdown heading/table/page preservation to PDF, OpenDocument, and EPUB, `ReadOptions.ExtraTextExtensions` (`--ext`), and `--sarif` in `Scrubkit.Tool`.

### 🚀 Features
- **Zero-Disk In-Memory Stream Extraction (`IStreamFileExtractor`)**: `FolderScrubber.ReadFileAsync(Stream, string)` now processes streams 100% in memory with zero temporary disk writes across all built-in and official add-on extractors.
- **Full Add-On Markdown Structure Parity (`IStructuredFileExtractor`)**: `ReadOptions.PreserveStructure` now preserves Markdown headings, tables, slide/sheet headers, and page sections across `Scrubkit.OpenDocument` (`.odt`/`.ods`/`.odp`), `Scrubkit.Epub` (`.epub`), and `Scrubkit.Pdf` (`.pdf`) alongside Office and HTML.
- **Expanded Config/Code Scanning (`ReadOptions.ExtraTextExtensions` & `--ext`)**: Built-in plain-text extraction now covers `.yaml`, `.yml`, `.toml`, `.ini`, and `.tsv` out of the box, plus arbitrary source/config extensions via `ReadOptions.ExtraTextExtensions` and CLI `--ext`.
- **SARIF 2.1.0 Code Scanning Output (`--sarif`)**: Added `--sarif <file>` to `Scrubkit.Tool` (and `sarif` input in `action.yml`) for GitHub Code Scanning / Security tab integration.

## 2.6.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v2.6.0` &nbsp;·&nbsp; 📅 2026-12-12

&nbsp;

---

Structure-Preserving Markdown Extraction & CLI Audit Summary Reports — Added `ReadOptions.PreserveStructure` to retain headings, paragraphs, and Markdown tables across Office and HTML documents, plus `--summary-json` and complete `.msg` / Legacy Office support in `Scrubkit.Tool`.

### 🚀 Features
- **Structure-Preserving Markdown Extraction (`ReadOptions.PreserveStructure`)**: Opt-in mode that preserves paragraph breaks, `#`–`######` Markdown headings, slide/sheet headers, and `| col | col |` Markdown tables across `.docx`, `.xlsx`, `.pptx`, `.html`, and text files — feeding directly into `ChunkMode.MarkdownSections` and `ChunkMode.Paragraphs`.
- **CLI Audit Summary Report (`--summary-json` & `--preserve-structure`)**: Added `--preserve-structure` and `--summary-json <file>` to `Scrubkit.Tool` (and inputs in `action.yml`) to emit machine-readable JSON summaries of scanned files, byte totals, warnings, and per-category redaction counts.

### 🐛 Bug Fixes
- **CLI Format Coverage (`Scrubkit.Tool`)**: Enabled Outlook `.msg` and Legacy Office (`.doc`, `.xls`, `.ppt`) extractors out of the box in `scrubkit scan`.

## 2.5.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v2.5.0` &nbsp;·&nbsp; 📅 2026-11-25

&nbsp;

---

Heading-Aware Semantic Chunking — Added `ChunkMode.Paragraphs` and `ChunkMode.MarkdownSections` to `Chunker` for structure-aware RAG document splitting and heading breadcrumb propagation.

### 🚀 Features
- **Semantic & Structure-Aware Chunking (`ChunkMode`)**: Added `ChunkOptions.Mode` supporting `FixedWindow` (default), `Paragraphs` (paragraph and sentence boundary snapping), and `MarkdownSections` (splits on `#`–`######` headings and populates `Chunk.Metadata["Section"]` with the active heading hierarchy).

## 2.4.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v2.4.0` &nbsp;·&nbsp; 📅 2026-11-22

&nbsp;

---

Compliance Redaction Presets & Turnkey GitHub Action — Added built-in redaction presets (`ForSecretsOnly`, `ForPciDss`, `ForGdpr`, `ForHipaa`) on `StandardRedactorOptions`, the `--preset` flag in `Scrubkit.Tool`, and a root `action.yml` for GitHub Actions CI/CD integration.

### 🚀 Features
- **Compliance & Domain Redaction Presets (`StandardRedactorOptions`)**: Added factory presets `ForSecretsOnly()`, `ForPciDss()`, `ForGdpr(tokenSalt)`, and `ForHipaa(tokenSalt)` for one-line secret scanning, payment card masking, and joinable pseudonymization.
- **CLI `--preset` Support (`Scrubkit.Tool`)**: Added `--preset <secrets|pci|gdpr|hipaa>` to `scrubkit scan`.
- **GitHub Actions Integration (`action.yml`)**: Added root composite `action.yml` enabling one-step offline secret/PII scanning and RAG corpus preprocessing in GitHub Actions workflows.

## 2.3.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v2.3.0` &nbsp;·&nbsp; 📅 2026-11-21

&nbsp;

---

Single-File & Stream Ingestion + CI/CD Secret & PII Gate — Added `FolderScrubber.ReadFileAsync` overloads for direct single-file and in-memory `Stream` extraction/redaction, plus `--fail-on-redaction` in `Scrubkit.Tool` for automated CI/CD pull-request gating.

### 🚀 Features
- **In-Memory `Stream` & Single-File Ingestion (`ReadFileAsync`)**: Added `FolderScrubber.ReadFileAsync(string filePath)` and `FolderScrubber.ReadFileAsync(Stream content, string fileName)` so ASP.NET Core web APIs (`IFormFile`), cloud blob streams, and message consumers can extract and scrub single documents directly in memory or on disk.
- **CI/CD Secret & PII Gate (`--fail-on-redaction`)**: Added `--fail-on-redaction` to `Scrubkit.Tool` (`scrubkit scan`), returning exit code `2` whenever secrets or PII are redacted (and automatically enabling `Standard` redaction when no level is specified).

## 2.2.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v2.2.0` &nbsp;·&nbsp; 📅 2026-11-21

&nbsp;

---

LTS Target Framework Consolidation & Documentation Refresh — Consolidated target frameworks across all 14 packages to `.NET 8.0 (LTS)`, `.NET 10.0 (LTS)`, and `.NET Standard 2.0`, refreshed all NuGet package READMEs, and enhanced public documentation.

## 2.1.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v2.1.0` &nbsp;·&nbsp; 📅 2026-10-02

&nbsp;

---

Multi-Targeting Expansion & CLI Enhancements — Expanded target frameworks across the entire 14-package ecosystem to explicitly target **.NET 9.0 (STS)** alongside **.NET 8.0 (LTS)**, **.NET 10.0**, and **.NET Standard 2.0**. Enhanced the `Scrubkit.Tool` CLI to automatically support PDF and image EXIF metadata out of the box.

### 🌐 Multi-Targeting & Framework Support
- **Explicit .NET 9.0 Targeting**: Added `net9.0` to `<TargetFrameworks>` across all 14 library packages, tool, samples, and test projects. Ensures direct native compilation for modern .NET 9 consumers with clear badges on NuGet.org.
- **Verified .NET 10.0 Support**: Maintained active multi-targeting for next-generation .NET 10 runtime across all packages.
- **Universal .NET Standard 2.0 Reach**: Maintained backwards compatibility with .NET Framework 4.6.1+, Mono, and existing legacy runtimes.

### 🛠️ CLI (`Scrubkit.Tool`) Out-of-the-Box Extractor Integration
- **Direct PDF & Image Support**: Integrated `Scrubkit.Pdf` and `Scrubkit.Images` into `Scrubkit.Tool` so `scrubkit scan <folder>` parses `.pdf` documents and image EXIF metadata by default with zero manual registration needed.

### 🧪 Test Suite & CI
- Test runner matrix expanded to execute all 575+ tests across `.NET 8.0`, `.NET 9.0`, and `.NET 10.0` runtimes simultaneously.

## 2.0.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v2.0.0` &nbsp;·&nbsp; 📅 2026-10-02

&nbsp;

---

Major Architecture Evolution — Modular Core Split 2.0. Core `Scrubkit` is now a lean, zero-external-dependency engine. PDF and Image EXIF extraction are extracted into dedicated modular packages (`Scrubkit.Pdf` and `Scrubkit.Images`).

### 🚀 Modular Architecture & New Packages

- **Zero-Dependency Core `Scrubkit`**: Core engine features built-in BCL extractors for Word (`.docx`), Excel (`.xlsx`), PowerPoint (`.pptx`), HTML (`.html`), RTF (`.rtf`), and Plain Text (`.txt`) with zero third-party dependencies.
- **New Package `Scrubkit.Pdf`**: PDF document text and metadata extractor powered by `PdfPig`. Provides fluent `.AddPdf()` registration extension for `ReadOptions`.
- **New Package `Scrubkit.Images`**: Image EXIF metadata extractor powered by `MetadataExtractor`. Provides fluent `.AddImages()` registration extension for `ReadOptions`.
- **Fluent Registration Extensions**: Standardized `.AddPdf()`, `.AddImages()`, `.AddEmail()`, `.AddOpenDocument()`, `.AddEpub()`, and `.AddLegacyOffice()` across format packages.
- **Updated `Scrubkit.All` Meta-Bundle**: Bundles the full 14-package family and ships `.AddAllExtractors()` extension method to auto-register all format extractors with a single call.

### 🧪 Test Suite & Dependency Modernization

- Expanded test suite with comprehensive theory test suites covering pattern redactions, concurrency scaling, buffer clipping, hashing, and escaping — reaching **575+ passing tests** across .NET 8 and .NET 10.
- Updated dependencies to latest stable releases: `PdfPig` (0.1.16), `MinVer` (8.0.0), `Microsoft.SourceLink.GitHub` (10.0.401), `Microsoft.NET.Test.Sdk` (18.10.1), `xunit.runner.visualstudio` (4.0.0), and BCL / DI / Logging abstractions (10.0.12).

## 1.12.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.12.0` &nbsp;·&nbsp; 📅 2026-08-24

&nbsp;

---

Engine Hardening & Micro-Optimizations — Zero-allocation text normalization, ReDoS regex safety timeouts, and RAG ingestion sample pipeline.

### ⚡ Performance & Engine Micro-Optimizations
- **Span-Based Text Normalization**: Replaced `Regex.Replace(@"\s+", " ").Trim()` with `FolderScrubber.Normalize`, leveraging `Span<T>` and `string.Create(targetLen, ...)` for single-pass zero/low-allocation whitespace normalization. Clean strings require **0 allocations** (same reference).

### 🔒 Security & ReDoS Resilience
- **Explicit Match Timeouts**: Configured all static built-in regex rules in `StandardRedactor` (`Email`, `CardLike`, `ConnectionUri`, `Jwt`, `PrivateKey`, etc.) with `TimeSpan.FromSeconds(1)` timeouts to protect against pathological Regular Expression Denial of Service (ReDoS).
- **ReDoS Unit Test Suite**: Added `ReDosTests.cs` verifying timeout safety on custom and built-in rules under adversarial inputs.

### 🚀 RAG Ingestion Sample & Documentation
- **`Scrubkit.Sample.RagIngestion`**: Added runnable sample application (`samples/Scrubkit.Sample.RagIngestion`) demonstrating offline folder scanning, automated PII redaction, text chunking via `Chunker`, and JSON manifest generation.
- **RAG Ingestion Guide**: Published [`docs/RAG-INGESTION-RECIPES.md`](docs/RAG-INGESTION-RECIPES.md) covering `Microsoft.Extensions.AI`, `SemanticKernel`, vector stores, and Parquet exports.

## 1.11.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.11.0` &nbsp;·&nbsp; 📅 2026-08-04

&nbsp;

---

Platform expansion — .NET 10.0 (LTS) target framework support across the entire library family.

### 🚀 `.NET 10.0 (LTS)` Support

- Added **`net10.0`** Target Framework Moniker across all library packages, integration extensions, CLI tool, sample, benchmark, and unit test projects.
- Multi-targeted `netstandard2.0;net8.0;net10.0` for core (`Scrubkit`), contracts (`Scrubkit.Abstractions`), extractor add-ons (`Scrubkit.Email`, `Scrubkit.OpenDocument`, `Scrubkit.Epub`, `Scrubkit.LegacyOffice`), integration packages (`Scrubkit.Extensions.DependencyInjection`, `Scrubkit.Extensions.MicrosoftExtensionsAI`, `Scrubkit.Extensions.SemanticKernel`), and the meta-bundle (`Scrubkit.All`).
- Multi-targeted `net8.0;net10.0` for columnar Parquet output (`Scrubkit.Parquet`) and the CLI application (`Scrubkit.Tool`).
- Multi-targeted `net8.0;net10.0` across all xUnit test projects in `tests/`, verifying full functionality on both .NET 8 and .NET 10 runtimes.

## 1.10.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.10.0` &nbsp;·&nbsp; 📅 2026-08-01

&nbsp;

---

Ecosystem integrations — native support for standard .NET AI orchestrators.

### 🚀 `Scrubkit.Extensions.MicrosoftExtensionsAI`

- New integration package bringing offline PII and secret redaction middleware to `Microsoft.Extensions.AI`.
- **`RedactingChatClient`** — wraps any `IChatClient` (such as OpenAI, Ollama, etc.) as a delegating client, sanitizing chat history and prompts before they are sent to external endpoints.
- **`RedactingEmbeddingGenerator`** — wraps `IEmbeddingGenerator` to redact text chunks before vectorization.
- **Fluent Builders** — pipeline configuration methods (e.g. `builder.UseRedaction(redactor)`).

### 🚀 `Scrubkit.Extensions.SemanticKernel`

- New integration package containing extensions for Microsoft's **Semantic Kernel** memory and vector store systems.
- **`ISemanticTextMemory` Extensions** — `SaveChunksAsync` and `ImportFolderAsync` automate folder scanning, redacting, chunking, and uploading to the legacy semantic memory store with stable chunk IDs and JSON metadata.
- **`IVectorStoreRecordCollection` Extensions** — `UpsertChunksAsync` and `ImportFolderAsync` map and ingest folder contents directly into modern .NET Vector Store collections using a user-supplied mapper.
- Multi-targets `netstandard2.0` and `net8.0` with suppressed `SKEXP0001` experimental warnings.

### 📦 `Scrubkit.All`

- Updated the meta-bundle package to reference the new integrations so developers get them out of the box.

## 1.9.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.9.0` &nbsp;·&nbsp; 📅 2026-07-28

&nbsp;

---

Legacy binary Office — the biggest remaining raw-format gap, closed with zero dependencies.

### 🚀 `Scrubkit.LegacyOffice` — `.doc` / `.xls` / `.ppt`

- New add-on package reads the **pre-2007 binary** Office formats: Word (`.doc`), Excel (`.xls`),
  and PowerPoint (`.ppt`). Body text becomes the record text and `Title` / `Author` / `Subject`
  become metadata (from the OLE `SummaryInformation`).
- **Zero-dependency** — parses the OLE2 compound file and each format's streams with the BCL
  (Word FIB + piece table, Excel shared-string table with `CONTINUE` splits, PowerPoint text
  atoms). No NPOI, no interop. Multi-targets `netstandard2.0`/`net8.0`.
- Each format's parser sits behind its own internal reader, so one can be improved or swapped
  without changing the package's public surface. Register via
  `ReadOptions.Extractors.Add(new LegacyOfficeExtractor())`; `Scrubkit.All` bundles it.
- `Buckets.For` now maps `.doc` to the **Document** bucket.

## 1.8.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.8.0` &nbsp;·&nbsp; 📅 2026-07-25

&nbsp;

---

Clean text out of HTML and RTF — markup stripped, not dumped.

### 🚀 HTML & RTF clean-text extractors

- **`.html` / `.htm`** now route to a new **`HtmlExtractor`**: it drops `<script>`/`<style>`
  blocks and comments, strips tags, decodes HTML entities, and pulls the document
  `<title>` into metadata — instead of returning the raw markup.
- **`.rtf`** now routes to a new **`RtfExtractor`**: it strips control words and groups,
  expands `\'hh` and `\uN` escapes, and drops non-text destinations (font/colour tables,
  pictures, document metadata).
- Both are **zero-dependency** (BCL only) and register ahead of the plain-text reader, so
  the previous "read verbatim, markup included" behaviour for these three extensions is
  replaced. `.xml` is still read as-is.

### 🚀 Outlook `.msg` support (`Scrubkit.Email`)

- **`MsgExtractor`** reads Outlook **`.msg`** (OLE2 / compound-file) messages, completing the
  email family alongside `.eml` — no new package. `From` / `To` / `Cc` / `Subject` / `Date`
  become metadata and the body becomes text; it prefers the Unicode MAPI property streams and
  falls back to ANSI. A small built-in compound-file reader keeps the add-on **zero-dependency**
  (only `Scrubkit.Abstractions`). Register it via `ReadOptions.Extractors.Add(new MsgExtractor())`.

### 🚀 De-identification: stable tokens & format-preserving masks

- **`StandardRedactorOptions.StableTokens`** gives each masked value a deterministic suffix
  (`[EMAIL_3f9a1c8e]`) so identical values collapse to the same token and records stay
  **joinable** for analytics. **`TokenSalt`** mixes in a secret so tokens can't be correlated
  across corpora or recovered by hashing candidate values.
- **`RevealLast`** renders a **format-preserving mask** that keeps the last _n_ characters of a
  value per category — e.g. `RevealLast["Card"] = 4` turns `4111 1111 1111 1111` into
  `**** **** **** 1111` (separators preserved; `MaskChar` configurable).
- Both surface through the CLI `--rules` JSON (`stableTokens`, `tokenSalt`, `revealLast`,
  `maskChar`). Spans and per-category counts are unchanged; de-identification is best-effort,
  not a cryptographic guarantee.

## 1.7.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.7.0` &nbsp;·&nbsp; 📅 2026-07-22

&nbsp;

---

Bring your own redaction rules — no code required.

### 🚀 Custom redaction rules

- **`StandardRedactorOptions.CustomRules`** takes caller-defined **`CustomRedactionRule`**s
  (`{ Category, Pattern, Token?, IgnoreCase }`) — your own regexes, reported under your own
  categories. They run **before** the built-in patterns, so a domain rule (e.g. an employee-ID
  format) wins an overlap with a looser built-in. Patterns compile with a **match timeout**, so a
  runaway regex can't hang a scan; an invalid pattern throws at construction.
- **CLI `--rules <file>`** loads custom rules plus `allow` / `deny` / `disable` lists from JSON
  and implies redaction (`--redact=aggressive` still composes). JSON parsing lives in the CLI, so
  the core stays zero-dependency.

## 1.6.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.6.0` &nbsp;·&nbsp; 📅 2026-07-22

&nbsp;

---

A capability release for real pipelines: only reprocess what changed.

### 🚀 Incremental scans + a manifest

- **`FolderScrubber.ReadChangesAsync(root, baseline)`** scrubs only the files that changed since
  a baseline **`Manifest`** — added / modified files are extracted and returned in
  `IncrementalResult.Changed`, gone-from-disk paths in `Removed`, and a complete up-to-date
  `Manifest` (changed + carried-forward unchanged) comes back to persist for next time.
  Unchanged files (same size + last-write time) are **never re-extracted**.
- **`Manifest`** is a zero-dependency text sidecar (`Manifest.Save` / `Manifest.Load`, and
  `Manifest.From(records)` after a full run) — one line per file, no extra packages.
- **CLI:** `scrubkit scan <folder> --since <manifest> --manifest <manifest> --out delta.jsonl`
  emits only the changed files and rewrites the manifest. A missing baseline = first run.

### 🚀 Exclude paths

- **`ReadOptions.ExcludePaths`** skips files by full path — so a run never ingests its own
  output. The CLI adds its `--out` and `--manifest` files automatically.

### 🔧 Fixes

- **CLI writes UTF-8 without a BOM** for CSV / JSON / JSON Lines / manifest output (a leading
  BOM tripped some downstream parsers).

## 1.5.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.5.0` &nbsp;·&nbsp; 📅 2026-07-21

&nbsp;

---

The tool release: run it from a shell, scrub secrets, and chunk for RAG.

### 🚀 A command-line tool — `Scrubkit.Tool`

- **New package `Scrubkit.Tool`** — a **`dotnet tool`** (`dotnet tool install -g Scrubkit.Tool`)
  that runs Scrubkit from any shell or CI with zero code:
  `scrubkit scan <folder> [--redact[=standard|aggressive]] [--format csv|json|jsonl|parquet]
  [--out <file>] [--hash] [--include .pdf,.docx] [--no-recurse] [--max-files N] [--max-bytes N]
  [--max-text N] [--local-time]`. The table goes to stdout (or `--out`); progress and a summary
  go to stderr, so output pipes cleanly. Exit code `0` on success, `1` on a usage / I/O error.
  Bundles the whole family (core + Email / OpenDocument / EPUB add-ons + Parquet output), so it
  handles every supported format out of the box.

### 🚀 Secret / credential detection

- **`StandardRedactor` now detects secrets** in recognisable formats at the **Standard** level:
  **PEM private keys** (`[PRIVATE_KEY]`), **JWTs** (`[JWT]`), **credentialed connection strings**
  (`scheme://user:pass@host` → `[CONNECTION_STRING]`), and cloud / service credentials — AWS
  access keys, Google API keys, GitHub and Slack tokens (`[API_KEY]`).
- At the **Aggressive** level it additionally flags `key = value` credential **assignments**
  (password / secret / token / api-key …) and long **high-entropy tokens** (`[SECRET]`).
- New `RedactionCategories`: `PrivateKey`, `ApiKey`, `Jwt`, `ConnectionString`, `Secret`. All the
  usual controls apply (per-category disable, custom tokens, allow / deny lists).

### 🚀 RAG kit — chunking + JSON Lines

- **New `Chunker`** splits a `FileRecord`'s text into overlapping windows ready for embedding /
  retrieval, carrying the source path, name, type, and metadata onto each `Chunk` along with its
  position (`Index` / `Count` / `StartOffset`). Configurable window and overlap via `ChunkOptions`;
  boundaries snap to whitespace by default so words aren't cut.
- **`TableWriter` gains JSON Lines output** — `ToJsonLines` / `WriteJsonLines` for both
  `FileRecord`s and `Chunk`s (one JSON object per line), the streaming-friendly default for
  embedding and log pipelines.

## 1.4.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.4.0` &nbsp;·&nbsp; 📅 2026-07-20

&nbsp;

---

A capability release: turn the scrubbed table into output, watch the run, and hash content.

### 🚀 Output: CSV / JSON and a new Parquet package

- **`TableWriter`** (in the core, zero-dependency) serializes the record table to **CSV** or
  **JSON** — `TableWriter.ToCsv(table)` / `ToJson(table)`. CSV is a flat, RFC 4180-quoted
  summary; JSON carries the full record including text, metadata, redaction counts, warnings,
  and content hash.
- **`Modified` timestamps are written in UTC** (trailing `Z`) by default. Pass **`utc: false`**
  to emit machine-local time instead — always with an explicit offset (e.g.
  `2026-07-19T15:30:00+05:30`) so the value stays unambiguous.
- **New package `Scrubkit.Parquet`** writes the table to Apache **Parquet** via Parquet.Net
  (`ParquetTableWriter`), for data-lake / analytics ingestion. **net8.0-only**; the core stays
  zero-dependency. Parquet always stores `Modified` as a UTC instant.
- **New meta-package `Scrubkit.All`** references the whole family (core + all extractor add-ons
  + DI + Parquet) in one install — for consumers who'd rather not assemble packages by hand.
  Ships no code of its own; Parquet joins only on net8.0.

### 🚀 Diagnostics and an ILogger seam

- **`ReadOptions.OnDiagnostic`** is a dependency-free `Action<ScrubDiagnostic>` hook the core
  fires per file — a `read` event on success, or a warning code (`extract-failed`,
  `skipped-content`, `text-clipped`, `stat-failed`, `hash-failed`) on a problem.
- **`AddScrubkit`** bridges that hook to **`ILogger`** when a logger factory is present, so the
  core takes no logging dependency.

### 🚀 Content hashing

- Opt-in **`ReadOptions.ComputeContentHash`** populates **`FileRecord.ContentHash`** with the
  file's lower-case hex **SHA-256**, bounded by `MaxBytesPerFile` (oversized files are
  stat-skipped and never read).

### 🔧 Changes

- **Default `MaxBytesPerFile` lowered to 10 MB.** Files over the limit are stat-skipped with a
  `skipped-content` warning rather than read into memory.
- **`FileRecord.Modified` is now UTC** (`DateTimeKind.Utc`) — the canonical, unambiguous form;
  convert consumer-side with `Modified.ToLocalTime()` for a local view.

### 🐛 Bug fixes

- **Redaction no longer drops a valid match that overlaps a higher-priority span.** The
  single-pass engine now masks claimed characters in a working copy, so a looser later pattern
  can't reach into text a more specific one already took.

### 🧰 Maintenance

- CI coverage floor raised to **99%** (actual line coverage ~99.8%).
- Added a **Privacy & disclaimer** section to the site and package READMEs.

## 1.3.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.3.0` &nbsp;·&nbsp; 📅 2026-07-19

&nbsp;

---

Two more add-on packages, a DI integration, and a published throughput number.

### 🚀 New package: Scrubkit.Epub

- **`Scrubkit.Epub`** reads **`.epub`** e-books: the OPF `Title` / `Author` / `Subject`
  become metadata and the XHTML spine (tags stripped, entities decoded) becomes text, in
  reading order. Zero dependencies beyond `Scrubkit.Abstractions`; `.epub` files come back
  as `Document` rows.

### 🚀 New package: Scrubkit.Extensions.DependencyInjection

- **`services.AddScrubkit(…)`** registers a configured `FolderScrubber` as a singleton for
  ASP.NET Core, worker services, and other generic hosts. Configure recursion, limits,
  add-on extractors, and an optional redactor via a `ReadOptions` hook (with an
  `IServiceProvider` overload for DI-resolved dependencies).

### 🏎️ Benchmarks

- Added a **BenchmarkDotNet** throughput harness (`benchmarks/`). A representative run
  extracts on the order of **~12,000 files/sec** (4-way parallel; ~4,900 sequential) over a
  mixed text-file corpus.

### 🐛 Bug fixes

- **`.epub` files now report `TypeBucket = "Document"`.** `Buckets.For` didn't map the
  extension, so `.epub` files extracted fine but bucketed as `Other`.

## 1.2.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.2.0` &nbsp;·&nbsp; 📅 2026-07-18

&nbsp;

---

Introduces the first **add-on packages**, exercising the `IFileExtractor` extension seam
end to end. Both reference only `Scrubkit.Abstractions`, so they pull in no PDF or image
libraries; register either via `ReadOptions.Extractors`.

### 🚀 New package: Scrubkit.Email

- **`Scrubkit.Email`** ships an `EmailExtractor` that reads **`.eml`** (MIME) files: the
  `From` / `To` / `Cc` / `Subject` / `Date` headers become metadata and the message body
  becomes text. It handles multipart messages, `base64` and `quoted-printable` transfer
  encodings, common charsets, and RFC 2047 encoded-word headers — preferring the
  `text/plain` part and falling back to `text/html`. Attachments are skipped. `.eml` files
  come back as `TypeBucket = "Email"` rows.

### 🚀 New package: Scrubkit.OpenDocument

- **`Scrubkit.OpenDocument`** ships an `OpenDocumentExtractor` that reads OpenDocument
  Format files from LibreOffice / OpenOffice — text documents (**`.odt`**), spreadsheets
  (**`.ods`**), and presentations (**`.odp`**). Body text becomes `Text` and the
  `Title` / `Author` / `Subject` properties become metadata. ODF is a zip of XML, read with
  the BCL — the same technique the built-in Office extractor uses. Files route to their
  natural buckets (`Document` / `Spreadsheet` / `Presentation`).

## 1.1.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.1.0` &nbsp;·&nbsp; 📅 2026-07-17

&nbsp;

---

Repositioned the package around **offline text + metadata extraction**. Redaction is now
**opt-in** instead of applied by default.

### ⚠️ Behavior change

- **Redaction is opt-in and caller-driven.** The core extracts and returns text + metadata
  exactly as read; it redacts only when you supply an `IRedactor` via `ReadOptions.Redactor`
  (or set a `Redaction` level). **1.0.0 redacted by default** — if you relied on that, set a
  redactor or level explicitly after upgrading.

### 📖 Positioning & docs

- Repositioned `Scrubkit` as **offline text + metadata extraction for .NET**. Updated the
  package `Title`, `Description`, tags, and both READMEs to lead with extraction.
- Refreshed the playground into a neutral extraction demo with an **extraction-view**
  screenshot (synthetic sample data only).
- Clarified that text-family formats (RTF / HTML / XML) are read as raw text.

### 🧪 Tests & tooling

- Expanded the test suite — extraction, extension filtering, record fields, opt-in and
  custom redaction, and edge cases (empty folders, uncapped limits, corrupt Office files,
  and a `stat-failed` guard).
- Added an **offline-guarantee test** that fails the build if either shipping assembly ever
  references a networking assembly.
- Added a **netstandard2.0 runtime test project** that runs the `netstandard2.0` build (its
  PolySharp polyfills and `GetValueOrDefault` shim) on the .NET 8 host, so the polyfilled
  paths are exercised at runtime — not just compiled.
- CI now publishes a **test-status summary** on every run.
- Tidied package author/copyright metadata and optimized the package icon.

### 🐛 Bug fixes

- **`.htm` files now report `TypeBucket = "Text"`.** `Buckets.For` mapped `.html` but not
  `.htm`, so `.htm` files extracted correctly yet were bucketed `Other`.


## 1.0.0

![Stable](https://img.shields.io/badge/release-Stable-2ea44f?style=flat-square) &nbsp; 🏷️ `v1.0.0` &nbsp;·&nbsp; 📅 2026-07-15

&nbsp;

---

Promoted from the preview to a **stable** release. Same engine and API as the preview —
**no new features and no bug fixes** — with a cleaner first impression and clearer, more
accurate wording throughout. The public API is stable under SemVer from here on.

### 📖 Documentation

- Redesigned the **NuGet package page** (README): a scannable highlights list, separate
  Install and Quick-start sections, a supported-formats table, and clear section dividers
  with more breathing room.
- Shortened the quick-start sample so long lines no longer cause a horizontal scrollbar on
  the package page.
- Redesigned the **`Scrubkit.Abstractions`** page with a focused example and a
  "what's inside" contract list.
- Added a **"Prepare a folder for RAG"** recipe to the package and project READMEs.
- Folded a short extension guide (writing a custom `IFileExtractor` or `IRedactor`) into the
  package README.

### 🔎 Discoverability & packaging

- Rewrote the package **description** to lead with the problem it solves — offline text +
  metadata extraction and scrubbing for RAG ingestion, search indexing, and data prep — and
  the formats it reads.
- Refreshed the **search tags** (added `text-extraction` and `office`; removed noise) so the
  right people can find it.

### 🛡️ Under the hood

- Enabled **package validation** — the build now checks that the `net8.0` and
  `netstandard2.0` API surfaces stay compatible within each package.

### ✍️ Wording & accuracy

- Removed references to add-on packages that aren't shipped yet, so the docs describe only
  what's available today.
- Reworded the scrubbing docs and code comments to plain, neutral language and softened
  absolute claims — the redactor is clearly described as **best-effort**.
- Tidied the playground output and XML doc comments to match.

### 🐛 Bug fixes

- _None — no behavior changed since the preview._

&nbsp;

## 0.1.0-preview.1

![Pre-release](https://img.shields.io/badge/release-Pre--release-d29922?style=flat-square) &nbsp; 🏷️ `v0.1.0-preview.1` &nbsp;·&nbsp; 📅 2026-07-13

&nbsp;

---

The first public release — everything Scrubkit does today shipped here.

### 🚀 Features

- **Point it at a folder, get a clean table back.** `FolderScrubber` walks a directory and
  returns one row per file — its text, metadata, and a tally of what was scrubbed — fully
  offline. Unreadable files never crash the run; problems show up as warnings instead.
- **Reads the common formats out of the box** — PDF, Word / Excel / PowerPoint
  (docx / xlsx / pptx), plain-text files (txt, md, csv, log, json, xml, html), and the
  camera/software info stored in image EXIF.
- **Scrubs common sensitive values** — emails, phone numbers, card numbers (validated with
  the Luhn check to cut false hits), SSNs, and IP addresses. An *Aggressive* mode also
  catches date-of-birth-like dates and long digit runs.
- **Handles big folders** — stream results as they're produced (`ReadStreamAsync`) and
  process several files at once (`MaxDegreeOfParallelism`), with output order preserved.
- **Extend it without forking** — plug in your own formats (`IFileExtractor`) or your own
  redaction (`IRedactor`); add-ons only need the tiny `Scrubkit.Abstractions` package.

### 🛠️ Under the hood

- Runs on **.NET 8** and **.NET Standard 2.0**.
- Reproducible, source-linked builds with symbol packages; automated tests and publishing.

### 🐛 Bug fixes

- _None — first release._
