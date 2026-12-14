// Copyright © 2026 jjopensoftworks-blip

using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Scrubkit;

/// <summary>
/// Reads <c>.epub</c> e-books. An EPUB is a zip: <c>META-INF/container.xml</c> points at the
/// OPF package file, whose <c>&lt;metadata&gt;</c> holds the book's properties and whose
/// <c>&lt;spine&gt;</c> lists the XHTML content documents in reading order.
/// </summary>
public sealed class EpubExtractor : IStructuredFileExtractor, IStreamFileExtractor
{
    private static readonly XNamespace Container = "urn:oasis:names:tc:opendocument:xmlns:container";
    private static readonly XNamespace Opf = "http://www.idpf.org/2007/opf";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly TimeSpan RxTimeout = TimeSpan.FromSeconds(1);

    /// <inheritdoc/>
    public bool CanHandle(string extension) => extension == ".epub";

    /// <inheritdoc/>
    public ExtractedContent Extract(string path) => Extract(path, preserveStructure: false);

    /// <inheritdoc/>
    public ExtractedContent Extract(string path, bool preserveStructure)
    {
        using var zip = ZipFile.OpenRead(path);
        return ExtractZip(zip, preserveStructure);
    }

    /// <inheritdoc/>
    public ExtractedContent Extract(Stream stream, string extension, bool preserveStructure = false)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        return ExtractZip(zip, preserveStructure);
    }

    private static ExtractedContent ExtractZip(ZipArchive zip, bool preserveStructure)
    {
        var opfPath = OpfPath(zip);
        if (opfPath is null) return ExtractedContent.Empty;

        var opfEntry = zip.GetEntry(opfPath);
        if (opfEntry is null) return ExtractedContent.Empty;

        XDocument opf;
        using (var s = opfEntry.Open()) opf = XDocument.Load(s);

        return new ExtractedContent(Meta(opf), Content(zip, opf, ZipDir(opfPath), preserveStructure));
    }

    private static string? OpfPath(ZipArchive zip)
    {
        var entry = zip.GetEntry("META-INF/container.xml");
        if (entry is null) return null;
        using var s = entry.Open();
        var xml = XDocument.Load(s);
        return xml.Descendants(Container + "rootfile")
            .FirstOrDefault()?.Attribute("full-path")?.Value;
    }

    private static Dictionary<string, string> Meta(XDocument opf)
    {
        var meta = new Dictionary<string, string>();
        Put(meta, "Title", opf.Descendants(Dc + "title").FirstOrDefault()?.Value);
        Put(meta, "Author", opf.Descendants(Dc + "creator").FirstOrDefault()?.Value);
        Put(meta, "Subject", opf.Descendants(Dc + "subject").FirstOrDefault()?.Value);
        return meta;
    }

    private static string Content(ZipArchive zip, XDocument opf, string baseDir, bool preserveStructure)
    {
        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in opf.Descendants(Opf + "item"))
        {
            var id = (string?)item.Attribute("id");
            var href = (string?)item.Attribute("href");
            if (id != null && href != null) manifest[id] = href;
        }

        var sb = new StringBuilder();
        foreach (var itemref in opf.Descendants(Opf + "itemref"))
        {
            var idref = (string?)itemref.Attribute("idref");
            if (idref is null || !manifest.TryGetValue(idref, out var href)) continue;

            var entry = zip.GetEntry(CombineZipPath(baseDir, href));
            if (entry is null) continue;

            using var reader = new StreamReader(entry.Open());
            var rawHtml = reader.ReadToEnd();
            var text = preserveStructure ? HtmlToMarkdown(rawHtml) : HtmlToText(rawHtml);
            if (text.Length > 0)
            {
                sb.Append(text).Append(preserveStructure ? "\n\n" : "\n");
            }
        }
        return sb.ToString().Trim();
    }

    // ---- XHTML -> text / Markdown (best-effort, dependency-free) ------------

    private static readonly Regex ScriptStyle =
        new(@"<(script|style|title)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled, RxTimeout);
    private static readonly Regex BlockTag =
        new(@"</?(?:p|div|h[1-6]|li|tr|br|blockquote|section)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled, RxTimeout);
    private static readonly Regex TableBlock =
        new(@"<table\b[^>]*>(.*?)</table\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled, RxTimeout);
    private static readonly Regex RowBlock =
        new(@"<tr\b[^>]*>(.*?)</tr\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled, RxTimeout);
    private static readonly Regex CellBlock =
        new(@"<t[hd]\b[^>]*>(.*?)</t[hd]\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled, RxTimeout);
    private static readonly Regex HeadingBlock =
        new(@"<h([1-6])\b[^>]*>(.*?)</h\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled, RxTimeout);
    private static readonly Regex ListItemOpen =
        new(@"<li\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled, RxTimeout);
    private static readonly Regex BrTag =
        new(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.Compiled, RxTimeout);
    private static readonly Regex BlockClose =
        new(@"</(?:p|div|section|article|blockquote|ul|ol|header|footer|main)\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled, RxTimeout);
    private static readonly Regex AnyTag = new("<[^>]+>", RegexOptions.Compiled, RxTimeout);
    private static readonly Regex HSpace = new(@"[ \t\f\v]+", RegexOptions.Compiled, RxTimeout);
    private static readonly Regex PaddedNewline = new(@" *\n *", RegexOptions.Compiled, RxTimeout);
    private static readonly Regex ManyNewlines = new(@"\n{2,}", RegexOptions.Compiled, RxTimeout);
    private static readonly Regex TripleNewlines = new(@"\n{3,}", RegexOptions.Compiled, RxTimeout);

    private static string HtmlToText(string html)
    {
        html = ScriptStyle.Replace(html, " ");
        html = BlockTag.Replace(html, "\n");
        html = AnyTag.Replace(html, " ");
        html = WebUtility.HtmlDecode(html);

        html = HSpace.Replace(html, " ");
        html = PaddedNewline.Replace(html, "\n");
        html = ManyNewlines.Replace(html, "\n");
        return html.Trim();
    }

    private static string HtmlToMarkdown(string html)
    {
        var text = ScriptStyle.Replace(html, " ");
        text = TableBlock.Replace(text, m => RenderTable(m.Groups[1].Value));
        text = HeadingBlock.Replace(text, m =>
        {
            int level = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var h = CleanInline(WebUtility.HtmlDecode(AnyTag.Replace(m.Groups[2].Value, " ")));
            return h.Length == 0 ? "\n\n" : $"\n\n{new string('#', level)} {h}\n\n";
        });
        text = ListItemOpen.Replace(text, "\n- ");
        text = BrTag.Replace(text, "\n");
        text = BlockClose.Replace(text, "\n\n");
        text = AnyTag.Replace(text, " ");
        text = WebUtility.HtmlDecode(text).Replace("\r\n", "\n").Replace('\r', '\n');
        text = HSpace.Replace(text, " ");
        text = PaddedNewline.Replace(text, "\n");
        text = TripleNewlines.Replace(text, "\n\n");
        return text.Trim();
    }

    private static string RenderTable(string innerHtml)
    {
        var rows = new List<List<string>>();
        foreach (Match rm in RowBlock.Matches(innerHtml))
        {
            var cells = new List<string>();
            foreach (Match cm in CellBlock.Matches(rm.Groups[1].Value))
            {
                var cell = CleanInline(WebUtility.HtmlDecode(AnyTag.Replace(cm.Groups[1].Value, " "))).Replace("|", "\\|");
                cells.Add(cell);
            }
            if (cells.Count > 0) rows.Add(cells);
        }
        if (rows.Count == 0) return "\n\n";

        int cols = rows.Max(r => r.Count);
        var sb = new StringBuilder("\n\n");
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
        return sb.ToString();
    }

    private static string CleanInline(string s) => HSpace.Replace(s.Replace('\r', ' ').Replace('\n', ' '), " ").Trim();

    // ---- zip path helpers ---------------------------------------------------

    private static string ZipDir(string entryPath)
    {
        var slash = entryPath.LastIndexOf('/');
        return slash < 0 ? "" : entryPath.Substring(0, slash);
    }

    private static string CombineZipPath(string baseDir, string href)
    {
        href = Uri.UnescapeDataString(href);
        var hash = href.IndexOf('#');
        if (hash >= 0) href = href.Substring(0, hash);

        var combined = baseDir.Length == 0 ? href : baseDir + "/" + href;
        var parts = new List<string>();
        foreach (var part in combined.Split('/'))
        {
            if (part.Length == 0 || part == ".") continue;
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else parts.Add(part);
        }
        return string.Join("/", parts);
    }

    private static void Put(Dictionary<string, string> meta, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) meta[key] = value!.Trim();
    }
}
