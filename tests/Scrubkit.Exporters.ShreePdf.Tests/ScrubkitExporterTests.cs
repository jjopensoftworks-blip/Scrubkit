// Copyright © 2026 jjopensoftworks-blip

using System.Text;
using Scrubkit;
using ShreePdf.Accessibility;
using ShreePdf.Metadata;
using ShreePdf.Security;
using Xunit;

namespace Scrubkit.Exporters.ShreePdf.Tests;

public class ShreePdfExporterTests
{
    private static FileRecord SampleRecord(string name, string text) => new()
    {
        Path = "C:/docs/" + name,
        Name = name,
        Extension = ".txt",
        Folder = "docs",
        SizeBytes = text.Length,
        Modified = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc),
        TypeBucket = "Text",
        Text = text,
        Metadata = new Dictionary<string, string> { ["Author"] = "Engineering" },
        Redactions = new Dictionary<string, int> { ["Email"] = 1 },
        Warnings = Array.Empty<string>(),
        ContentHash = "deadbeef",
    };

    [Fact]
    public void SaveAsRedactedPdf_FromRecords_WritesValidSanitizedPdfWithRagAndPdfUa()
    {
        var records = new[]
        {
            SampleRecord("intake.txt", "Contact: alice@secret-corp.com | SSN: 123-45-6789"),
            SampleRecord("notes.txt", "Clean quarterly summary without sensitive data."),
        };

        string outPath = Path.Combine(Path.GetTempPath(), $"scrubkit_test_{Guid.NewGuid():N}.pdf");
        try
        {
            string saved = records.SaveAsRedactedPdf(outPath, title: "Compliance Audit");
            Assert.Equal(outPath, saved);
            Assert.True(File.Exists(outPath));

            byte[] bytes = File.ReadAllBytes(outPath);
            Assert.True(bytes.Length > 500);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));

            // Smart PII sanitization removes any lingering email/SSN from stream & RAG metadata
            string? ragJson = RagMetadataManager.ExtractAstJsonFromPdfBytes(bytes);
            Assert.NotNull(ragJson);
            Assert.DoesNotContain("alice@secret-corp.com", ragJson, StringComparison.Ordinal);
            Assert.DoesNotContain("123-45-6789", ragJson, StringComparison.Ordinal);

            var ua = PdfUaValidator.Validate(bytes);
            Assert.True(ua.IsCompliant);
        }
        finally
        {
            if (File.Exists(outPath)) File.Delete(outPath);
        }
    }

    [Fact]
    public void ToRedactedPdfBytes_SingleRecordAndChunks_ProducesValidPdfs()
    {
        var single = SampleRecord("memo.txt", "Memo content with key sk-proj-abcdefghijklmnop123456.");
        byte[] singlePdf = single.ToRedactedPdfBytes(options: new ShreePdfExportOptions
        {
            Theme = ShreePdfExportTheme.ExecutiveMinimal,
            PiiPreset = PiiRedactionPreset.Hipaa,
            Password = "DocLock!2026"
        });

        Assert.Equal("%PDF-", Encoding.ASCII.GetString(singlePdf, 0, 5));
        string raw = Encoding.Latin1.GetString(singlePdf);
        Assert.Contains("% Encryption: AES-256", raw, StringComparison.Ordinal);

        var chunks = new[]
        {
            new Chunk
            {
                Path = "C:/docs/memo.txt",
                Name = "memo.txt",
                TypeBucket = "Text",
                Index = 0,
                Count = 1,
                StartOffset = 0,
                Text = "Chunk text for bob@example.org",
            }
        };

        byte[] chunkPdf = chunks.ToRedactedPdfBytes("RAG Chunks");
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(chunkPdf, 0, 5));
        string? chunkRag = RagMetadataManager.ExtractAstJsonFromPdfBytes(chunkPdf);
        Assert.NotNull(chunkRag);
        Assert.DoesNotContain("bob@example.org", chunkRag, StringComparison.Ordinal);
    }
}
