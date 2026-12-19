// Copyright © 2026 jjopensoftworks-blip

using System.Globalization;
using System.Text;
using ShreePdf.Fluent;
using ShreePdf.Security;

namespace Scrubkit;

/// <summary>
/// Built-in visual theme presets for <see cref="ShreePdfExporterExtensions"/>.
/// </summary>
public enum ShreePdfExportTheme
{
    SaaSAnalytics = 0,
    ExecutiveMinimal = 1,
    GlassmorphicDark = 2,
}

/// <summary>
/// Options controlling how Scrubkit records and chunks are rendered to a redacted vector PDF.
/// </summary>
public sealed record ShreePdfExportOptions
{
    public ShreePdfExportTheme Theme { get; init; } = ShreePdfExportTheme.SaaSAnalytics;
    public bool IncludeSummaryTable { get; init; } = true;
    public bool IncludeDocumentSections { get; init; } = true;
    public int MaxExcerptLength { get; init; } = 2000;
    public bool EnablePdfUaAccessibility { get; init; } = true;
    public bool EnableRagMetadata { get; init; } = true;
    public bool EnforceSmartPiiSanitization { get; init; } = true;
    public PiiRedactionPreset PiiPreset { get; init; } = PiiRedactionPreset.Standard;
    public string? Password { get; init; }
}

/// <summary>
/// 1-line vector PDF export extensions for Scrubkit <see cref="FileRecord"/> tables,
/// individual <see cref="FileRecord"/> instances, and RAG <see cref="Chunk"/> sequences.
/// </summary>
public static class ShreePdfExporterExtensions
{
    /// <summary>
    /// Renders a sequence of <see cref="FileRecord"/> rows into a styled, redacted vector PDF
    /// and saves it to <paramref name="filePath"/>.
    /// </summary>
    public static string SaveAsRedactedPdf(
        this IEnumerable<FileRecord> records,
        string filePath,
        string? title = null,
        ShreePdfExportOptions? options = null)
    {
        if (records is null) throw new ArgumentNullException(nameof(records));
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("File path is required.", nameof(filePath));

        byte[] pdfBytes = records.ToRedactedPdfBytes(title, options);
        WriteBytes(filePath, pdfBytes);
        return filePath;
    }

    /// <summary>
    /// Renders a sequence of <see cref="FileRecord"/> rows into a styled, redacted vector PDF byte array.
    /// </summary>
    public static byte[] ToRedactedPdfBytes(
        this IEnumerable<FileRecord> records,
        string? title = null,
        ShreePdfExportOptions? options = null)
    {
        if (records is null) throw new ArgumentNullException(nameof(records));
        options ??= new ShreePdfExportOptions();

        var list = records as IList<FileRecord> ?? records.ToList();
        string docTitle = string.IsNullOrWhiteSpace(title) ? "Scrubkit Redacted Document Report" : title!;
        Document doc = CreateConfiguredDocument(docTitle, options);

        int totalRedactions = list.Sum(r => r.Redactions?.Values.Sum() ?? 0);
        int sensitiveFiles = list.Count(r => r.HasSensitiveData);

        doc.AddHeading(docTitle, 1)
           .AddText(
               $"Files scanned: {list.Count}  |  Files with redacted PII: {sensitiveFiles}  |  Total redactions: {totalRedactions}",
               fontSize: 10.5f,
               color: doc.Theme.MutedTextColor);

        if (options.IncludeSummaryTable && list.Count > 0)
        {
            doc.AddHeading("Document Inventory", 2);
            var rows = new List<string[]>
            {
                new[] { "File", "Type", "Size (KB)", "Redactions", "Warnings" },
            };

            foreach (var r in list)
            {
                int redCount = r.Redactions?.Values.Sum() ?? 0;
                string sizeKb = (r.SizeBytes / 1024.0).ToString("0.1", CultureInfo.InvariantCulture);
                string warnCount = r.Warnings is { Count: > 0 } ? r.Warnings.Count.ToString(CultureInfo.InvariantCulture) : "0";
                rows.Add(new[]
                {
                    r.Name,
                    r.TypeBucket,
                    sizeKb,
                    redCount.ToString(CultureInfo.InvariantCulture),
                    warnCount,
                });
            }

            doc.AddMarkdown(BuildMarkdownTable(rows));
        }

        if (options.IncludeDocumentSections)
        {
            var piiOptions = PiiDetectionOptions.FromPreset(options.PiiPreset);
            foreach (var r in list)
            {
                doc.AddHeading(r.Name, 2);
                doc.AddText(
                    $"Type: {r.TypeBucket}  |  Folder: {r.Folder}  |  Modified (UTC): {r.Modified.ToUniversalTime():yyyy-MM-dd HH:mm:ss}Z",
                    fontSize: 9.5f,
                    color: doc.Theme.MutedTextColor);

                if (r.Metadata is { Count: > 0 })
                {
                    var metaPairs = r.Metadata.Take(6).Select(kv => $"{kv.Key}: {SanitizeText(kv.Value, options, piiOptions)}");
                    doc.AddText(string.Join("  ·  ", metaPairs), fontSize: 9f, color: doc.Theme.MutedTextColor);
                }

                string body = string.IsNullOrWhiteSpace(r.Text)
                    ? "(No text content extracted)"
                    : Truncate(SanitizeText(r.Text, options, piiOptions), options.MaxExcerptLength);

                doc.AddText(body, fontSize: 10.5f);
            }
        }

        return FinalizeBytes(doc, options);
    }

    /// <summary>
    /// Renders a single <see cref="FileRecord"/> into a styled, redacted vector PDF and saves it to <paramref name="filePath"/>.
    /// </summary>
    public static string SaveAsRedactedPdf(
        this FileRecord record,
        string filePath,
        string? title = null,
        ShreePdfExportOptions? options = null)
    {
        if (record is null) throw new ArgumentNullException(nameof(record));
        return SaveAsRedactedPdf(new[] { record }, filePath, title ?? record.Name, options);
    }

    /// <summary>
    /// Renders a single <see cref="FileRecord"/> into a styled, redacted vector PDF byte array.
    /// </summary>
    public static byte[] ToRedactedPdfBytes(
        this FileRecord record,
        string? title = null,
        ShreePdfExportOptions? options = null)
    {
        if (record is null) throw new ArgumentNullException(nameof(record));
        return ToRedactedPdfBytes(new[] { record }, title ?? record.Name, options);
    }

    /// <summary>
    /// Renders a sequence of RAG <see cref="Chunk"/>s into a styled, redacted vector PDF and saves it to <paramref name="filePath"/>.
    /// </summary>
    public static string SaveAsRedactedPdf(
        this IEnumerable<Chunk> chunks,
        string filePath,
        string? title = null,
        ShreePdfExportOptions? options = null)
    {
        if (chunks is null) throw new ArgumentNullException(nameof(chunks));
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("File path is required.", nameof(filePath));

        byte[] pdfBytes = chunks.ToRedactedPdfBytes(title, options);
        WriteBytes(filePath, pdfBytes);
        return filePath;
    }

    /// <summary>
    /// Renders a sequence of RAG <see cref="Chunk"/>s into a styled, redacted vector PDF byte array.
    /// </summary>
    public static byte[] ToRedactedPdfBytes(
        this IEnumerable<Chunk> chunks,
        string? title = null,
        ShreePdfExportOptions? options = null)
    {
        if (chunks is null) throw new ArgumentNullException(nameof(chunks));
        options ??= new ShreePdfExportOptions();

        var list = chunks as IList<Chunk> ?? chunks.ToList();
        string docTitle = string.IsNullOrWhiteSpace(title) ? "Scrubkit RAG Chunks Export" : title!;
        Document doc = CreateConfiguredDocument(docTitle, options);
        var piiOptions = PiiDetectionOptions.FromPreset(options.PiiPreset);

        doc.AddHeading(docTitle, 1)
           .AddText($"Total RAG Chunks: {list.Count}", fontSize: 10.5f, color: doc.Theme.MutedTextColor);

        foreach (var chunk in list)
        {
            doc.AddHeading($"{chunk.Name} — Chunk {chunk.Index + 1}/{Math.Max(1, chunk.Count)}", 2);
            string body = Truncate(SanitizeText(chunk.Text, options, piiOptions), options.MaxExcerptLength);
            doc.AddText(body, fontSize: 10.5f);
        }

        return FinalizeBytes(doc, options);
    }

    private static Document CreateConfiguredDocument(string title, ShreePdfExportOptions options)
    {
        var theme = options.Theme switch
        {
            ShreePdfExportTheme.ExecutiveMinimal => ThemePresets.ExecutiveMinimal,
            ShreePdfExportTheme.GlassmorphicDark => ThemePresets.GlassmorphicDark,
            _ => ThemePresets.SaaSAnalytics,
        };

        var doc = Document.Create(title)
            .SetAuthor("Scrubkit + ShreePdf")
            .WithTheme(theme)
            .EnableAutoFit()
            .EnableRagMetadata(options.EnableRagMetadata)
            .EnablePdfUaAccessibility(options.EnablePdfUaAccessibility);

        if (!string.IsNullOrEmpty(options.Password))
        {
            doc.EnableEncryption(options.Password);
        }

        return doc;
    }

    private static byte[] FinalizeBytes(Document doc, ShreePdfExportOptions options)
    {
        byte[] bytes = doc.GenerateBytes();
        if (options.EnforceSmartPiiSanitization)
        {
            var piiOptions = PiiDetectionOptions.FromPreset(options.PiiPreset);
            bytes = PdfRedactor.RedactWithSmartPii(bytes, style: null, piiOptions, out _);
        }
        return bytes;
    }

    private static string SanitizeText(string text, ShreePdfExportOptions options, PiiDetectionOptions piiOptions)
    {
        if (string.IsNullOrEmpty(text) || !options.EnforceSmartPiiSanitization)
        {
            return text;
        }
        return SmartPiiDetector.MaskText(text, piiOptions);
    }

    private static string Truncate(string text, int maxLength)
    {
        if (maxLength <= 0 || text.Length <= maxLength) return text;
        return text.Substring(0, maxLength) + "…";
    }

    private static string BuildMarkdownTable(List<string[]> rows)
    {
        if (rows.Count == 0) return string.Empty;
        var sb = new StringBuilder();
        sb.Append("| ").Append(string.Join(" | ", rows[0].Select(EscapeCell))).AppendLine(" |");
        sb.Append("| ").Append(string.Join(" | ", rows[0].Select(_ => "---"))).AppendLine(" |");
        for (int i = 1; i < rows.Count; i++)
        {
            sb.Append("| ").Append(string.Join(" | ", rows[i].Select(EscapeCell))).AppendLine(" |");
        }
        return sb.ToString();
    }

    private static string EscapeCell(string value) =>
        (value ?? string.Empty).Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");

    private static void WriteBytes(string filePath, byte[] bytes)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        File.WriteAllBytes(filePath, bytes);
    }
}
