// Copyright © 2026 jjopensoftworks-blip

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Scrubkit;

/// <summary>Text + core properties from OOXML Office files (.docx / .pptx / .xlsx).</summary>
public sealed class OfficeExtractor : IStructuredFileExtractor, IStreamFileExtractor
{
    private static readonly XNamespace W  = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace A  = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace S  = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

    private readonly bool _preserveStructure;

    /// <summary>Creates an Office extractor that flattens text runs.</summary>
    public OfficeExtractor() : this(false) { }

    /// <summary>
    /// Creates an Office extractor, optionally emitting Markdown headings, paragraphs, and tables
    /// when <paramref name="preserveStructure"/> is <c>true</c>.
    /// </summary>
    public OfficeExtractor(bool preserveStructure)
    {
        _preserveStructure = preserveStructure;
    }

    public bool CanHandle(string extension) => extension is ".docx" or ".pptx" or ".xlsx";

    public ExtractedContent Extract(string path) => Extract(path, _preserveStructure);

    public ExtractedContent Extract(string path, bool preserveStructure)
    {
        using var zip = ZipFile.OpenRead(path);
        return ExtractZip(zip, Path.GetExtension(path).ToLowerInvariant(), preserveStructure);
    }

    public ExtractedContent Extract(Stream stream, string extension, bool preserveStructure = false)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        return ExtractZip(zip, extension.ToLowerInvariant(), preserveStructure || _preserveStructure);
    }

    private static ExtractedContent ExtractZip(ZipArchive zip, string ext, bool preserveStructure)
    {
        var meta = CoreProps(zip);
        var text = ext switch
        {
            ".docx" => preserveStructure ? DocxStructured(zip) : Docx(zip),
            ".pptx" => preserveStructure ? PptxStructured(zip) : Pptx(zip),
            ".xlsx" => preserveStructure ? XlsxStructured(zip) : Xlsx(zip),
            _ => "",
        };
        return new ExtractedContent(meta, text);
    }

    private static string Docx(ZipArchive zip)
    {
        var body = zip.GetEntry("word/document.xml");
        if (body is null) return "";
        using var s = body.Open();
        var xml = XDocument.Load(s);
        return string.Join(" ", xml.Descendants(W + "t").Select(e => e.Value));
    }

    private static string DocxStructured(ZipArchive zip)
    {
        var entry = zip.GetEntry("word/document.xml");
        if (entry is null) return "";
        using var s = entry.Open();
        var xml = XDocument.Load(s);
        var body = xml.Root!.Element(W + "body") ?? xml.Root;

        var sb = new StringBuilder();
        foreach (var el in body.Elements())
        {
            if (el.Name == W + "p")
            {
                var para = FolderScrubber.Normalize(string.Join(" ", el.Descendants(W + "t").Select(t => t.Value)));
                if (para.Length == 0) continue;

                var style = el.Element(W + "pPr")?.Element(W + "pStyle")?.Attribute(W + "val")?.Value;
                var level = HeadingLevel(style);
                if (level > 0)
                    sb.Append(new string('#', level)).Append(' ').Append(para).Append("\n\n");
                else
                    sb.Append(para).Append("\n\n");
            }
            else if (el.Name == W + "tbl")
            {
                var rows = el.Elements(W + "tr")
                    .Select(tr => tr.Elements(W + "tc")
                        .Select(tc => EscapeCell(FolderScrubber.Normalize(
                            string.Join(" ", tc.Descendants(W + "t").Select(t => t.Value)))))
                        .ToList())
                    .Where(r => r.Count > 0)
                    .ToList();

                AppendMarkdownTable(sb, rows);
            }
        }
        return FolderScrubber.NormalizeLines(sb.ToString());
    }

    private static int HeadingLevel(string? style)
    {
        if (style is null || !style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase))
            return 0;

        var tail = style.Substring("Heading".Length).Trim();
        return int.TryParse(tail, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lvl) && lvl is >= 1 and <= 6
            ? lvl
            : 0;
    }

    private static string Pptx(ZipArchive zip)
    {
        var sb = new StringBuilder();
        foreach (var p in zip.Entries
            .Where(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase)
                        && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName))
        {
            using var s = p.Open();
            var xml = XDocument.Load(s);
            foreach (var t in xml.Descendants(A + "t")) sb.Append(t.Value).Append(' ');
        }
        return sb.ToString();
    }

    private static string PptxStructured(ZipArchive zip)
    {
        var sb = new StringBuilder();
        int slideNo = 0;
        foreach (var p in zip.Entries
            .Where(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase)
                        && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName))
        {
            slideNo++;
            using var s = p.Open();
            var xml = XDocument.Load(s);
            var paras = xml.Descendants(A + "p")
                .Select(ap => FolderScrubber.Normalize(string.Join(" ", ap.Descendants(A + "t").Select(t => t.Value))))
                .Where(t => t.Length > 0)
                .ToList();

            if (paras.Count == 0)
            {
                var flat = FolderScrubber.Normalize(string.Join(" ", xml.Descendants(A + "t").Select(t => t.Value)));
                if (flat.Length > 0) paras.Add(flat);
            }

            if (paras.Count > 0)
            {
                sb.Append("## Slide ").Append(slideNo).Append("\n\n");
                sb.Append(string.Join("\n", paras)).Append("\n\n");
            }
        }
        return FolderScrubber.NormalizeLines(sb.ToString());
    }

    private static string Xlsx(ZipArchive zip)
    {
        var shared = zip.GetEntry("xl/sharedStrings.xml");
        if (shared is null) return "";
        using var s = shared.Open();
        var xml = XDocument.Load(s);
        return string.Join(" ", xml.Descendants(S + "t").Select(e => e.Value));
    }

    private static string XlsxStructured(ZipArchive zip)
    {
        var sheets = zip.Entries
            .Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase)
                        && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName)
            .ToList();

        if (sheets.Count == 0)
            return Xlsx(zip);

        var sharedStrings = new List<string>();
        var sharedEntry = zip.GetEntry("xl/sharedStrings.xml");
        if (sharedEntry is not null)
        {
            using var ss = sharedEntry.Open();
            var sxml = XDocument.Load(ss);
            foreach (var si in sxml.Descendants(S + "si"))
                sharedStrings.Add(string.Concat(si.Descendants(S + "t").Select(t => t.Value)));
        }

        var sb = new StringBuilder();
        int sheetNo = 0;
        foreach (var sheet in sheets)
        {
            sheetNo++;
            using var s = sheet.Open();
            var xml = XDocument.Load(s);
            var rows = new List<List<string>>();

            foreach (var row in xml.Descendants(S + "row"))
            {
                var cells = new List<string>();
                foreach (var c in row.Elements(S + "c"))
                {
                    var type = c.Attribute("t")?.Value;
                    string val;
                    if (type == "s")
                    {
                        var rawIdx = c.Element(S + "v")?.Value;
                        val = int.TryParse(rawIdx, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx)
                              && idx >= 0 && idx < sharedStrings.Count
                            ? sharedStrings[idx]
                            : "";
                    }
                    else if (type == "inlineStr")
                    {
                        val = string.Concat(c.Descendants(S + "t").Select(t => t.Value));
                    }
                    else
                    {
                        val = c.Element(S + "v")?.Value ?? "";
                    }
                    cells.Add(EscapeCell(FolderScrubber.Normalize(val)));
                }
                if (cells.Any(cell => cell.Length > 0))
                    rows.Add(cells);
            }

            if (rows.Count > 0)
            {
                sb.Append("## Sheet ").Append(sheetNo).Append("\n\n");
                AppendMarkdownTable(sb, rows);
            }
        }
        return FolderScrubber.NormalizeLines(sb.ToString());
    }

    internal static void AppendMarkdownTable(StringBuilder sb, List<List<string>> rows)
    {
        if (rows.Count == 0) return;
        int cols = rows.Max(r => r.Count);

        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            sb.Append('|');
            for (int c = 0; c < cols; c++)
            {
                var cell = c < row.Count ? row[c] : "";
                sb.Append(' ').Append(cell).Append(" |");
            }
            sb.Append('\n');

            if (r == 0)
            {
                sb.Append('|');
                for (int c = 0; c < cols; c++)
                    sb.Append(" --- |");
                sb.Append('\n');
            }
        }
        sb.Append('\n');
    }

    internal static string EscapeCell(string s) => s.Replace("|", "\\|");

    private static Dictionary<string, string> CoreProps(ZipArchive zip)
    {
        var meta = new Dictionary<string, string>();
        var core = zip.GetEntry("docProps/core.xml");
        if (core is null) return meta;
        using var s = core.Open();
        var xml = XDocument.Load(s);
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
