// Copyright © 2026 jjopensoftworks-blip

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Scrubkit;

/// <summary>
/// Reads OpenDocument Format files — text documents (<c>.odt</c>), spreadsheets
/// (<c>.ods</c>), and presentations (<c>.odp</c>) produced by LibreOffice / OpenOffice.
///
/// An ODF file is a zip containing <c>content.xml</c> (the body) and <c>meta.xml</c>
/// (document properties). This reads both straight from the zip with the BCL — the same
/// approach the built-in Office (OOXML) extractor uses — so it needs no dependencies beyond
/// <c>Scrubkit.Abstractions</c>. Register it via <see cref="ReadOptions.Extractors"/>.
/// </summary>
public sealed class OpenDocumentExtractor : IStructuredFileExtractor, IStreamFileExtractor
{
    private static readonly XNamespace Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace Text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace Table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private static readonly XNamespace Draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

    /// <inheritdoc/>
    public bool CanHandle(string extension) => extension is ".odt" or ".ods" or ".odp";

    /// <inheritdoc/>
    public ExtractedContent Extract(string path) => Extract(path, preserveStructure: false);

    /// <inheritdoc/>
    public ExtractedContent Extract(string path, bool preserveStructure)
    {
        using var zip = ZipFile.OpenRead(path);
        return ExtractZip(zip, Path.GetExtension(path).ToLowerInvariant(), preserveStructure);
    }

    /// <inheritdoc/>
    public ExtractedContent Extract(Stream stream, string extension, bool preserveStructure = false)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        return ExtractZip(zip, extension.ToLowerInvariant(), preserveStructure);
    }

    private static ExtractedContent ExtractZip(ZipArchive zip, string ext, bool preserveStructure) =>
        new(Meta(zip), preserveStructure ? ContentStructured(zip, ext) : Content(zip));

    private static string Content(ZipArchive zip)
    {
        var entry = zip.GetEntry("content.xml");
        if (entry is null) return "";

        using var stream = entry.Open();
        var xml = XDocument.Load(stream);
        var body = xml.Descendants(Office + "body").FirstOrDefault();
        if (body is null) return "";

        var blocks = body.Descendants()
            .Where(e => (e.Name == Text + "p" || e.Name == Text + "h")
                        && !e.Ancestors().Any(a => a.Name == Text + "p" || a.Name == Text + "h"))
            .Select(e => e.Value);

        return string.Join("\n", blocks);
    }

    private static string ContentStructured(ZipArchive zip, string ext)
    {
        var entry = zip.GetEntry("content.xml");
        if (entry is null) return "";

        using var stream = entry.Open();
        var xml = XDocument.Load(stream);
        var body = xml.Descendants(Office + "body").FirstOrDefault();
        if (body is null) return "";

        if (ext == ".ods" || body.Element(Office + "spreadsheet") is not null)
            return RenderSpreadsheet(body.Element(Office + "spreadsheet") ?? body);

        if (ext == ".odp" || body.Element(Office + "presentation") is not null)
            return RenderPresentation(body.Element(Office + "presentation") ?? body);

        var textContainer = body.Element(Office + "text") ?? body;
        var sb = new StringBuilder();
        RenderOdtBlocks(textContainer, sb);
        return sb.ToString().Trim();
    }

    private static void RenderOdtBlocks(XElement container, StringBuilder sb)
    {
        foreach (var el in container.Elements())
        {
            if (el.Name == Text + "h")
            {
                var heading = CleanInline(el.Value);
                if (heading.Length == 0) continue;
                var rawLvl = (string?)el.Attribute(Text + "outline-level");
                var lvl = int.TryParse(rawLvl, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                    ? Math.Min(6, Math.Max(1, n))
                    : 1;
                sb.Append(new string('#', lvl)).Append(' ').Append(heading).Append("\n\n");
            }
            else if (el.Name == Text + "p")
            {
                var para = CleanInline(el.Value);
                if (para.Length > 0) sb.Append(para).Append("\n\n");
            }
            else if (el.Name == Text + "list")
            {
                foreach (var item in el.Elements(Text + "list-item"))
                {
                    var line = CleanInline(item.Value);
                    if (line.Length > 0) sb.Append("- ").Append(line).Append('\n');
                }
                sb.Append('\n');
            }
            else if (el.Name == Table + "table")
            {
                AppendMarkdownTable(sb, ExtractTableRows(el));
            }
            else
            {
                RenderOdtBlocks(el, sb);
            }
        }
    }

    private static string RenderSpreadsheet(XElement root)
    {
        var sb = new StringBuilder();
        int sheetNo = 0;
        foreach (var tbl in root.Elements(Table + "table"))
        {
            sheetNo++;
            var rows = ExtractTableRows(tbl);
            if (rows.Count == 0) continue;
            var name = CleanInline((string?)tbl.Attribute(Table + "name") ?? "");
            sb.Append("## ").Append(name.Length > 0 ? name : "Sheet " + sheetNo.ToString(CultureInfo.InvariantCulture)).Append("\n\n");
            AppendMarkdownTable(sb, rows);
        }
        return sb.ToString().Trim();
    }

    private static string RenderPresentation(XElement root)
    {
        var sb = new StringBuilder();
        int slideNo = 0;
        foreach (var page in root.Elements(Draw + "page"))
        {
            slideNo++;
            var paras = page.Descendants()
                .Where(e => (e.Name == Text + "p" || e.Name == Text + "h")
                            && !e.Ancestors().Any(a => a.Name == Text + "p" || a.Name == Text + "h"))
                .Select(e => CleanInline(e.Value))
                .Where(s => s.Length > 0)
                .ToList();
            if (paras.Count == 0) continue;
            sb.Append("## Slide ").Append(slideNo.ToString(CultureInfo.InvariantCulture)).Append("\n\n");
            sb.Append(string.Join("\n", paras)).Append("\n\n");
        }
        return sb.ToString().Trim();
    }

    private static List<List<string>> ExtractTableRows(XElement tableEl)
    {
        var rows = new List<List<string>>();
        foreach (var rowEl in tableEl.Descendants(Table + "table-row"))
        {
            var cells = new List<string>();
            foreach (var cellEl in rowEl.Elements(Table + "table-cell"))
            {
                var val = CleanInline(cellEl.Value).Replace("|", "\\|");
                var repAttr = (string?)cellEl.Attribute(Table + "number-columns-repeated");
                int repeat = int.TryParse(repAttr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) && r > 1
                    ? Math.Min(r, 32)
                    : 1;
                if (val.Length == 0 && repeat > 4) repeat = 1; // drop ODF's trailing empty column padding
                for (int i = 0; i < repeat; i++) cells.Add(val);
            }
            while (cells.Count > 0 && cells[cells.Count - 1].Length == 0)
                cells.RemoveAt(cells.Count - 1);
            if (cells.Count > 0) rows.Add(cells);
        }
        return rows;
    }

    private static void AppendMarkdownTable(StringBuilder sb, List<List<string>> rows)
    {
        if (rows.Count == 0) return;
        int cols = rows.Max(r => r.Count);
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            sb.Append('|');
            for (int c = 0; c < cols; c++)
                sb.Append(' ').Append(c < row.Count ? row[c] : "").Append(" |");
            sb.Append('\n');
            if (r == 0)
            {
                sb.Append('|');
                for (int c = 0; c < cols; c++) sb.Append(" --- |");
                sb.Append('\n');
            }
        }
        sb.Append('\n');
    }

    private static string CleanInline(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var sb = new StringBuilder(s.Length);
        bool ws = false;
        foreach (var c in s.Trim())
        {
            if (char.IsWhiteSpace(c)) { if (!ws) { sb.Append(' '); ws = true; } }
            else { sb.Append(c); ws = false; }
        }
        return sb.ToString();
    }

    private static Dictionary<string, string> Meta(ZipArchive zip)
    {
        var meta = new Dictionary<string, string>();
        var entry = zip.GetEntry("meta.xml");
        if (entry is null) return meta;

        using var stream = entry.Open();
        var xml = XDocument.Load(stream);
        Put(meta, "Title", xml.Descendants(Dc + "title").FirstOrDefault()?.Value);
        Put(meta, "Author", xml.Descendants(Dc + "creator").FirstOrDefault()?.Value);
        Put(meta, "Subject", xml.Descendants(Dc + "subject").FirstOrDefault()?.Value);
        return meta;
    }

    private static void Put(Dictionary<string, string> meta, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) meta[key] = value!.Trim();
    }
}
