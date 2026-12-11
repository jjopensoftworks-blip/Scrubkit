# Scrubkit

![Scrubkit — offline text + metadata extraction for .NET](https://raw.githubusercontent.com/jjopensoftworks-blip/Scrubkit/main/assets/banner.png)

[![CI](https://github.com/jjopensoftworks-blip/Scrubkit/actions/workflows/ci.yml/badge.svg)](https://github.com/jjopensoftworks-blip/Scrubkit/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/Scrubkit.svg)](https://www.nuget.org/packages/Scrubkit)
[![Downloads](https://img.shields.io/badge/downloads-39.5k%2B%20total-blue.svg)](https://www.nuget.org/packages?q=Scrubkit)
[![License: MPL 2.0](https://img.shields.io/badge/License-MPL_2.0-brightgreen.svg)](https://github.com/jjopensoftworks-blip/Scrubkit/blob/main/LICENSE)

**[🌐 Website](https://jjopensoftworks-blip.github.io/Scrubkit/)** · **[📦 NuGet](https://www.nuget.org/packages/Scrubkit)** · **[📝 Changelog](https://github.com/jjopensoftworks-blip/Scrubkit/blob/main/CHANGELOG.md)**

**Point it at a folder — get back a clean table of file text + metadata, fully offline.**

Scrubkit walks a directory and pulls text and metadata out of common file types, returning
one row per file. Everything runs locally — no network calls, no telemetry — so it's a
natural first step for RAG ingestion, search indexing, and on-device data prep.

![Scrubkit playground output — a table of extracted files with type, size and text length](https://raw.githubusercontent.com/jjopensoftworks-blip/Scrubkit/main/assets/playground.png)

---

## Highlights

- **100% Offline** — no network calls, no telemetry.
- **Zero-dependency core** — Modern Office (`.docx`, `.xlsx`, `.pptx`), HTML, RTF, and plain text out of the box with zero external dependencies; plug in modular add-ons for PDF (`.AddPdf()`), image EXIF (`.AddImages()`), email (`.AddEmail()`), OpenDocument (`.AddOpenDocument()`), EPUB (`.AddEpub()`), and legacy Office (`.AddLegacyOffice()`), or install [`Scrubkit.All`](https://www.nuget.org/packages/Scrubkit.All) for one-line `.AddAllExtractors()`.
- **Scrub PII & secrets** — opt-in redaction of emails, cards, IPs, and secrets (API keys,
  JWTs, private keys, connection strings).
- **RAG-ready** — a `Chunker` for overlapping windows and CSV / JSON / **JSON Lines** / Parquet output, plus native integrations for `Microsoft.Extensions.AI` and `Semantic Kernel`.
- **Incremental** — re-scan only what changed via a lightweight `Manifest` (`ReadChangesAsync`).
- **Runs from a shell** — the [`scrubkit`](https://www.nuget.org/packages/Scrubkit.Tool) CLI (`dotnet tool`) scans a folder with zero code (includes PDF and image EXIF out of the box).
- **Pluggable** — add or override formats with `IFileExtractor`.
- **Scales** — stream results and process files in parallel for large trees.
- **Multi-target** — `net8.0`, `net10.0`, and `netstandard2.0`.

---

## Install

```sh
# Zero-dependency core (Office OOXML, HTML, RTF, Plain Text + PII Redactor + Chunker)
dotnet add package Scrubkit

# Or install the full bundle (adds PDF, Image EXIF, Email, OpenDocument, EPUB, LegacyOffice, AI/SK/DI, Parquet)
dotnet add package Scrubkit.All
```

## Quick start

```csharp
using Scrubkit;

var options = new ReadOptions { Recursion = Recursion.AllNested }
    // .AddPdf()              // with Scrubkit.Pdf
    // .AddImages()           // with Scrubkit.Images
    // .AddAllExtractors()    // with Scrubkit.All
    ;

var scrubber = new FolderScrubber(options);
IReadOnlyList<FileRecord> table = await scrubber.ReadAsync(@"C:\Docs");

foreach (var r in table)
    Console.WriteLine($"{r.Name} — {r.TypeBucket} — {r.Text.Length} chars");

// Or scrub a single file or in-memory Stream (web upload / cloud blob):
FileRecord single = await scrubber.ReadFileAsync(@"C:\Docs\contract.docx");
FileRecord fromStream = await scrubber.ReadFileAsync(uploadStream, "invoice.pdf");
```

Each `FileRecord` gives you the file's `Text`, `Metadata`, `TypeBucket`, `SizeBytes`,
`Modified`, and any `Warnings`.

---

## Supported formats

| Category | Extensions | Package / Registration |
| --- | --- | --- |
| Modern Office | DOCX, XLSX, PPTX | Built into `Scrubkit` (zero-dep) |
| Web / markup / rich text | HTML, HTM, RTF | Built into `Scrubkit` (zero-dep) |
| Plain text & data | TXT, MD, CSV, LOG, JSON, XML, YAML, INI | Built into `Scrubkit` (zero-dep) |
| PDF documents | PDF | `Scrubkit.Pdf` (`.AddPdf()`) |
| Images (EXIF metadata) | JPG, PNG, TIFF, HEIC, WebP, GIF, BMP | `Scrubkit.Images` (`.AddImages()`) |
| Email | EML, MSG | `Scrubkit.Email` (`.AddEmail()`) |
| OpenDocument | ODT, ODS, ODP | `Scrubkit.OpenDocument` (`.AddOpenDocument()`) |
| eBooks | EPUB | `Scrubkit.Epub` (`.AddEpub()`) |
| Legacy binary Office | DOC, XLS, PPT | `Scrubkit.LegacyOffice` (`.AddLegacyOffice()`) |

HTML and RTF are stripped to **clean text** (tags/control words removed, entities decoded).
Plain-text formats are read as-is — markup in XML is **not** stripped.
Images yield **EXIF metadata only** (make / model / software) — no pixels, no OCR.
Unknown types return a metadata-only row. Extraction never throws to the caller —
per-file problems land in `FileRecord.Warnings`.

---

## Large folders: stream & parallelize

`ReadAsync` buffers the whole table. For big trees, stream records as they're produced
and process files concurrently:

```csharp
var options = new ReadOptions { MaxDegreeOfParallelism = 4 };

await foreach (var r in new FolderScrubber(options).ReadStreamAsync(@"C:\Docs"))
    Index(r);
```

Output order is preserved. Above a degree of 1, custom extractors should be thread-safe
(the built-ins are).

---

## Incremental: re-scan only what changed

Keep a lightweight `Manifest` (size + last-write time per file) and, on the next run, extract
only the added or modified files — unchanged ones are never re-read:

```csharp
var scrubber = new FolderScrubber();
var baseline = File.Exists("state.txt")
    ? Manifest.Load(new StreamReader("state.txt"))
    : Manifest.Empty;

IncrementalResult result = await scrubber.ReadChangesAsync(@"C:\Docs", baseline);

foreach (var doc in result.Changed) Index(doc);        // added + modified — (re)embed these
foreach (var gone in result.Removed) index.Delete(gone); // drop deleted files downstream

using var w = new StreamWriter("state.txt");
result.Manifest.Save(w);                                // persist for next time
```

Change detection is size + last-write time (no re-read), so a touched-but-identical file counts
as modified. The manifest is a zero-dependency text sidecar.

---

## Recipe: prepare a folder for RAG

Stream a document folder straight into a vector store — text + metadata ready to embed,
rows with no text skipped:

```csharp
var scrubber = new FolderScrubber(new ReadOptions
{
    MaxTextLength = 8_000,   // keep chunks index-friendly
    PreserveStructure = true, // preserve Markdown headings, paragraphs & tables
    Redaction = RedactionLevel.Standard
});

var chunker = new Chunker(new ChunkOptions
{
    Mode = ChunkMode.MarkdownSections, // or FixedWindow / Paragraphs
    MaxChars = 1_000,
    OverlapChars = 100
});

await foreach (var doc in scrubber.ReadStreamAsync(@"C:\Docs"))
{
    if (doc.Text.Length == 0) continue;   // skip metadata-only rows

    foreach (var chunk in chunker.Chunk(doc))   // overlapping windows, carrying path + metadata
        await index.UpsertAsync(
            id: $"{chunk.Path}#{chunk.Index}",
            text: chunk.Text,                    // ready to embed
            metadata: chunk.Metadata);
}
```

The `Chunker` splits each file's text into overlapping windows (whitespace-snapped by default so
words aren't cut), and `TableWriter.ToJsonLines(chunker.Chunk(table))` writes them straight to
**JSON Lines** for a batch embedding pipeline.

---

## Redact PII & secrets

Redaction is opt-in — set a `Redaction` level (or supply your own `IRedactor`). The built-in
`StandardRedactor` masks emails, phones, Luhn-checked cards, SSNs, IPs, IBANs, and **secrets in
recognisable formats** — PEM private keys, JWTs, credentialed connection strings, and AWS /
Google / GitHub / Slack keys. **Aggressive** additionally catches `key = value` credential
assignments and high-entropy tokens.

```csharp
var scrubber = new FolderScrubber(new ReadOptions { Redaction = RedactionLevel.Standard });
// "AWS key AKIAIOSFODNN7EXAMPLE" → "AWS key [API_KEY]"

// Or use a built-in domain preset (ForSecretsOnly, ForPciDss, ForGdpr, ForHipaa):
var secretScrubber = new FolderScrubber(new ReadOptions
{
    Redactor = new StandardRedactor(StandardRedactorOptions.ForSecretsOnly())
});
```

Add your own **custom rules** (matched before the built-ins) plus allow/deny/disable lists via
`StandardRedactorOptions` — or from a JSON file with the CLI's `--rules`:

```csharp
var options = new StandardRedactorOptions { Level = RedactionLevel.Standard };
options.CustomRules.Add(new CustomRedactionRule { Category = "EmployeeId", Pattern = @"\bE\d{6}\b", Token = "[EMP]" });
var scrubber = new FolderScrubber(new ReadOptions { Redactor = new StandardRedactor(options) });
```

**De-identify while keeping data joinable.** Turn on `StableTokens` so identical values collapse
to the same deterministic token (`jane@example.com` → `[EMAIL_3f9a1c8e]`), and use `RevealLast`
for a format-preserving mask that keeps a value's tail (e.g. the last 4 of a card):

```csharp
var options = new StandardRedactorOptions { Level = RedactionLevel.Standard, StableTokens = true };
options.TokenSalt = "per-deployment-secret";   // so tokens can't be correlated or reversed
options.RevealLast["Card"] = 4;                 // 4111 1111 1111 1111 -> **** **** **** 1111
```

De-identification is best-effort, not a cryptographic guarantee — with a low-entropy value and no
salt, a stable token can be recovered by hashing candidates; set `TokenSalt` to mitigate that.

---

## Export the table

Serialize the records to CSV, JSON, or JSON Lines with the zero-dependency `TableWriter` (or
to Parquet via the separate **`Scrubkit.Parquet`** package):

```csharp
string csv   = TableWriter.ToCsv(table);
string json  = TableWriter.ToJson(table);
string jsonl = TableWriter.ToJsonLines(table);   // one record per line — RAG / log pipelines
```

Timestamps (`Modified`) are written in **UTC** with a trailing `Z`. Need machine-local time
instead? Pass `utc: false` — the value is emitted with an explicit offset (e.g.
`2026-07-19T15:30:00+05:30`) so it stays unambiguous:

```csharp
string localJson = TableWriter.ToJson(table, utc: false);
string localCsv  = TableWriter.ToCsv(table, utc: false);
```

`FileRecord.Modified` is itself always `DateTimeKind.Utc`, so you can equally convert
consumer-side with `record.Modified.ToLocalTime()`. (Parquet always stores UTC — a Parquet
timestamp is an instant, so convert on read if you want a local view.)

---

## Extend it

Add a format by implementing `IFileExtractor` — it's tried before the built-ins, so you
can also override one:

```csharp
public sealed class MyExtractor : IFileExtractor
{
    public bool CanHandle(string ext) => ext == ".xyz";
    public ExtractedContent Extract(string path) => new(metadata, text);
}

options.Extractors.Add(new MyExtractor());
```

Extracted text is returned exactly as read. To transform it — redaction, masking,
normalization — supply an `IRedactor` via `ReadOptions.Redactor`; it's entirely opt-in and
your choice.

Shipping an add-on as its own package? Reference **`Scrubkit.Abstractions`** (contracts
only) to stay lightweight.

---

## Privacy & disclaimer

**Private by design** — 100% offline, no network calls, no telemetry; your files never leave
your machine (enforced by an offline-guarantee test).

**Best-effort, not a guarantee** — redaction is opt-in, best-effort pattern matching that
*will* miss things; it is **not a compliance tool**. Provided as-is under the MPL-2.0, no
warranty.

*100% offline — no network calls, no telemetry.*
