# Scrubkit.Exporters.ShreePdf

Export **Scrubkit** `FileRecord` tables, individual documents, and RAG `Chunk` collections directly to themed, PDF/UA-accessible, RAG-indexed vector PDFs in a single line:

```csharp
using Scrubkit;

var records = FolderScrubber.Scan("./docs", new ReadOptions { RedactSensitiveData = true });

// 1-line export to a styled, redacted vector PDF
records.SaveAsRedactedPdf("sanitized-report.pdf", title: "Compliance Audit Report");
```

Works 100% offline with zero headless browser dependencies.
