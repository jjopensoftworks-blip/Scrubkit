// Copyright © 2026 jjopensoftworks-blip

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Scrubkit;

/// <summary>
/// Clean text from HTML (.html / .htm): drops <c>&lt;script&gt;</c>/<c>&lt;style&gt;</c>
/// blocks and comments, strips the remaining tags, decodes entities, and collapses
/// whitespace. The document <c>&lt;title&gt;</c> is pulled into metadata. Best-effort and
/// regex-based — not a full HTML parser (keeps the core zero-dependency).
/// </summary>
public sealed class HtmlExtractor : IStructuredFileExtractor, IStreamFileExtractor
{
    private static readonly TimeSpan RxTimeout = TimeSpan.FromSeconds(1);

    // Script/style bodies are markup noise, not readable text — drop tag *and* content.
    private static readonly Regex ScriptOrStyle = new(
        @"<(script|style)\b[^>]*>.*?</\1\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline, RxTimeout);

    private static readonly Regex Comment = new(@"<!--.*?-->", RegexOptions.Singleline, RxTimeout);
    private static readonly Regex Tag = new(@"<[^>]+>", RegexOptions.Singleline, RxTimeout);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.None, RxTimeout);
    private static readonly Regex TitleTag = new(
        @"<title\b[^>]*>(.*?)</title\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, RxTimeout);

    private static readonly Regex TableBlock = new(
        @"<table\b[^>]*>(.*?)</table\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, RxTimeout);
    private static readonly Regex RowBlock = new(
        @"<tr\b[^>]*>(.*?)</tr\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, RxTimeout);
    private static readonly Regex CellBlock = new(
        @"<t[hd]\b[^>]*>(.*?)</t[hd]\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, RxTimeout);
    private static readonly Regex HeadingBlock = new(
        @"<h([1-6])\b[^>]*>(.*?)</h\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, RxTimeout);
    private static readonly Regex ListItemOpen = new(
        @"<li\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, RxTimeout);
    private static readonly Regex BrTag = new(
        @"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.Singleline, RxTimeout);
    private static readonly Regex BlockClose = new(
        @"</(p|div|section|article|blockquote|ul|ol|header|footer|main)\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline, RxTimeout);

    private readonly bool _preserveStructure;

    /// <summary>Creates an HTML extractor that flattens tags into single-line clean text.</summary>
    public HtmlExtractor() : this(false) { }

    /// <summary>
    /// Creates an HTML extractor, optionally preserving headings, paragraphs, list items, and
    /// Markdown tables when <paramref name="preserveStructure"/> is <c>true</c>.
    /// </summary>
    public HtmlExtractor(bool preserveStructure)
    {
        _preserveStructure = preserveStructure;
    }

    public bool CanHandle(string extension) => extension is ".html" or ".htm";

    public ExtractedContent Extract(string path) => Extract(path, _preserveStructure);

    public ExtractedContent Extract(string path, bool preserveStructure) =>
        ParseHtml(File.ReadAllText(path), preserveStructure);

    public ExtractedContent Extract(Stream stream, string extension, bool preserveStructure = false)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);
        return ParseHtml(reader.ReadToEnd(), preserveStructure || _preserveStructure);
    }

    private static ExtractedContent ParseHtml(string html, bool preserveStructure)
    {
        var meta = new Dictionary<string, string>();
        var title = TitleTag.Match(html);
        if (title.Success)
        {
            var t = Clean(Tag.Replace(title.Groups[1].Value, " "));
            if (!string.IsNullOrWhiteSpace(t)) meta["Title"] = t;
        }

        var text = ScriptOrStyle.Replace(html, " ");
        text = Comment.Replace(text, " ");
        text = TitleTag.Replace(text, " ");   // already captured in metadata; not body text

        if (!preserveStructure)
        {
            text = Tag.Replace(text, " ");
            return new ExtractedContent(meta, Clean(text));
        }

        text = TableBlock.Replace(text, m => RenderTable(m.Groups[1].Value));
        text = HeadingBlock.Replace(text, m =>
        {
            int level = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var headingText = Clean(Tag.Replace(m.Groups[2].Value, " "));
            return headingText.Length == 0 ? "\n\n" : $"\n\n{new string('#', level)} {headingText}\n\n";
        });
        text = ListItemOpen.Replace(text, "\n- ");
        text = BrTag.Replace(text, "\n");
        text = BlockClose.Replace(text, "\n\n");
        text = Tag.Replace(text, " ");

        return new ExtractedContent(meta, FolderScrubber.NormalizeLines(WebUtility.HtmlDecode(text)));
    }

    private static string RenderTable(string innerHtml)
    {
        var rows = new List<List<string>>();
        foreach (Match rm in RowBlock.Matches(innerHtml))
        {
            var cells = new List<string>();
            foreach (Match cm in CellBlock.Matches(rm.Groups[1].Value))
            {
                var cellText = Clean(Tag.Replace(cm.Groups[1].Value, " "));
                cells.Add(OfficeExtractor.EscapeCell(cellText));
            }
            if (cells.Count > 0)
                rows.Add(cells);
        }

        if (rows.Count == 0) return "\n\n";
        var sb = new StringBuilder("\n\n");
        OfficeExtractor.AppendMarkdownTable(sb, rows);
        return sb.ToString();
    }

    // Decode entities, then collapse whitespace (tags become spaces, so runs are common).
    private static string Clean(string s) =>
        Whitespace.Replace(WebUtility.HtmlDecode(s), " ").Trim();
}
