// Copyright © 2026 jjopensoftworks-blip

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Scrubkit;

/// <summary>Text (all pages, bounded) + info-dictionary metadata from PDFs.</summary>
public sealed class PdfExtractor : IStructuredFileExtractor, IStreamFileExtractor
{
    private const int MaxRawChars = 500_000; // hard ceiling; final clip happens in the reader

    public bool CanHandle(string extension) => extension == ".pdf";

    public ExtractedContent Extract(string path) => Extract(path, preserveStructure: false);

    public ExtractedContent Extract(string path, bool preserveStructure)
    {
        using var doc = PdfDocument.Open(path);
        return ExtractDoc(doc, preserveStructure);
    }

    public ExtractedContent Extract(Stream stream, string extension, bool preserveStructure = false)
    {
        if (stream.CanSeek)
        {
            using var doc = PdfDocument.Open(stream);
            return ExtractDoc(doc, preserveStructure);
        }

        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        ms.Position = 0;
        using var bufferedDoc = PdfDocument.Open(ms);
        return ExtractDoc(bufferedDoc, preserveStructure);
    }

    private static ExtractedContent ExtractDoc(PdfDocument doc, bool preserveStructure)
    {
        var meta = new Dictionary<string, string>();
        Put(meta, "Title", doc.Information.Title);
        Put(meta, "Author", doc.Information.Author);
        Put(meta, "Subject", doc.Information.Subject);
        meta["Pages"] = doc.NumberOfPages.ToString(CultureInfo.InvariantCulture);

        var sb = new StringBuilder();
        foreach (var page in doc.GetPages())
        {
            if (preserveStructure)
            {
                var ordered = ContentOrderTextExtractor.GetText(page, addDoubleNewline: true);
                var pageText = (string.IsNullOrWhiteSpace(ordered) ? page.Text : ordered)
                    .Replace("\r\n", "\n").Replace('\r', '\n').Trim();
                if (pageText.Length > 0)
                {
                    sb.Append("## Page ").Append(page.Number.ToString(CultureInfo.InvariantCulture)).Append("\n\n");
                    sb.Append(pageText).Append("\n\n");
                }
            }
            else
            {
                sb.Append(page.Text).Append('\n');
            }

            if (sb.Length > MaxRawChars) break;
        }
        return new ExtractedContent(meta, sb.ToString());
    }

    private static void Put(Dictionary<string, string> meta, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) meta[key] = value!.Trim();
    }
}
