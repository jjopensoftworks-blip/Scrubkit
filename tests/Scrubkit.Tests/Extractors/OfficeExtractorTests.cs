// Copyright © 2026 jjopensoftworks-blip

using System.IO.Compression;
using Scrubkit;
using Xunit;

namespace Scrubkit.Tests.Extractors;

public class OfficeExtractorTests : IDisposable
{
    private readonly List<string> _temp = new();

    public void Dispose()
    {
        foreach (var p in _temp)
            try { File.Delete(p); } catch { /* best-effort */ }
    }

    /// <summary>Writes a minimal OOXML (zip) file with the given entries.</summary>
    private string Ooxml(string ext, params (string name, string xml)[] entries)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ext);
        _temp.Add(path);
        using var zip = ZipFile.Open(path, ZipArchive_CreateMode);
        foreach (var (name, xml) in entries)
        {
            var entry = zip.CreateEntry(name);
            using var w = new StreamWriter(entry.Open());
            w.Write(xml);
        }
        return path;
    }

    private const ZipArchiveMode ZipArchive_CreateMode = ZipArchiveMode.Create;

    private const string Core =
        "<cp:coreProperties xmlns:cp=\"x\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">" +
        "<dc:title>Q3 Report</dc:title><dc:creator>author@example.com</dc:creator>" +
        "<dc:subject>Finance</dc:subject></cp:coreProperties>";

    [Fact]
    public void Docx_extracts_body_text_and_core_properties()
    {
        const string doc =
            "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
            "<w:body><w:p><w:r><w:t>Hello</w:t></w:r><w:r><w:t>world</w:t></w:r></w:p></w:body></w:document>";
        var path = Ooxml(".docx", ("word/document.xml", doc), ("docProps/core.xml", Core));

        var content = new OfficeExtractor().Extract(path);

        Assert.Contains("Hello", content.Text);
        Assert.Contains("world", content.Text);
        Assert.Equal("Q3 Report", content.Metadata["Title"]);
        Assert.Equal("author@example.com", content.Metadata["Author"]);
        Assert.Equal("Finance", content.Metadata["Subject"]);
    }

    [Fact]
    public void Xlsx_extracts_shared_strings()
    {
        const string shared =
            "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<si><t>Alpha</t></si><si><t>Beta</t></si></sst>";
        var path = Ooxml(".xlsx", ("xl/sharedStrings.xml", shared));

        var content = new OfficeExtractor().Extract(path);

        Assert.Contains("Alpha", content.Text);
        Assert.Contains("Beta", content.Text);
    }

    [Fact]
    public void Pptx_extracts_text_from_all_slides_in_order()
    {
        string Slide(string t) =>
            "<sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">" +
            $"<a:t>{t}</a:t></sld>";
        var path = Ooxml(".pptx",
            ("ppt/slides/slide1.xml", Slide("First")),
            ("ppt/slides/slide2.xml", Slide("Second")));

        var content = new OfficeExtractor().Extract(path);

        Assert.Contains("First", content.Text);
        Assert.Contains("Second", content.Text);
        Assert.True(content.Text.IndexOf("First", StringComparison.Ordinal)
                  < content.Text.IndexOf("Second", StringComparison.Ordinal));
    }

    [Fact]
    public void Extract_returns_core_props_but_no_body_for_an_unknown_office_extension()
    {
        // A valid OOXML container whose extension isn't one of the three known bodies:
        // core properties still read, but the body switch falls through to empty text.
        var path = Ooxml(".zipx", ("docProps/core.xml", Core));

        var content = new OfficeExtractor().Extract(path);

        Assert.Equal("", content.Text);
        Assert.Equal("Q3 Report", content.Metadata["Title"]);
    }

    [Fact]
    public async Task FolderScrubber_scrubs_pii_in_office_metadata()
    {
        // The author field is an email — it must be scrubbed out of the metadata too.
        var dir = Path.Combine(Path.GetTempPath(), "scrubkit-office-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var doc = "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
                      "<w:body><w:p><w:r><w:t>body</w:t></w:r></w:p></w:body></w:document>";
            var path = Path.Combine(dir, "report.docx");
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (var (name, xml) in new[] { ("word/document.xml", doc), ("docProps/core.xml", Core) })
                {
                    using var w = new StreamWriter(zip.CreateEntry(name).Open());
                    w.Write(xml);
                }
            }

            var opts = new ReadOptions { Redaction = RedactionLevel.Standard };
            var rec = Assert.Single(await new FolderScrubber(opts).ReadAsync(dir));

            Assert.Equal("Document", rec.TypeBucket);
            Assert.Equal("[EMAIL]", rec.Metadata["Author"]);
            Assert.True(rec.Redactions["Email"] >= 1);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Docx_preserve_structure_emits_markdown_headings_paragraphs_and_tables()
    {
        const string doc =
            "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>" +
            "<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:r><w:t>Executive Summary</w:t></w:r></w:p>" +
            "<w:p><w:r><w:t>   </w:t></w:r></w:p>" +
            "<w:p><w:pPr><w:pStyle w:val=\"BodyText\"/></w:pPr><w:r><w:t>First paragraph.</w:t></w:r></w:p>" +
            "<w:p><w:pPr><w:pStyle w:val=\"Heading 2\"/></w:pPr><w:r><w:t>Metrics</w:t></w:r></w:p>" +
            "<w:p><w:pPr><w:pStyle w:val=\"Heading9\"/></w:pPr><w:r><w:t>Fallback</w:t></w:r></w:p>" +
            "<w:tbl>" +
            "<w:tr><w:tc><w:p><w:r><w:t>Name</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Score</w:t></w:r></w:p></w:tc></w:tr>" +
            "<w:tr><w:tc><w:p><w:r><w:t>A|B</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>99</w:t></w:r></w:p></w:tc></w:tr>" +
            "</w:tbl>" +
            "<w:tbl></w:tbl>" +
            "</w:body></w:document>";

        var path = Ooxml(".docx", ("word/document.xml", doc));
        var content = new OfficeExtractor(preserveStructure: true).Extract(path);

        Assert.Contains("# Executive Summary\n\nFirst paragraph.\n\n## Metrics", content.Text);
        Assert.Contains("\n\nFallback\n\n", content.Text);
        Assert.Contains("| Name | Score |\n| --- | --- |\n| A\\|B | 99 |", content.Text);

        var emptyDocx = Ooxml(".docx", ("docProps/core.xml", Core));
        Assert.Equal("", new OfficeExtractor(preserveStructure: true).Extract(emptyDocx).Text);
    }

    [Fact]
    public void Pptx_preserve_structure_emits_slide_headings_and_paragraphs()
    {
        const string slide1 =
            "<sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">" +
            "<a:p><a:t>Title One</a:t></a:p><a:p><a:t>Bullet One</a:t></a:p></sld>";
        const string slide2 =
            "<sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">" +
            "<a:t>Flat Slide Two</a:t></sld>";

        var path = Ooxml(".pptx", ("ppt/slides/slide1.xml", slide1), ("ppt/slides/slide2.xml", slide2));
        var content = new OfficeExtractor(preserveStructure: true).Extract(path);

        Assert.Contains("## Slide 1\n\nTitle One\nBullet One", content.Text);
        Assert.Contains("## Slide 2\n\nFlat Slide Two", content.Text);
    }

    [Fact]
    public void Xlsx_preserve_structure_emits_sheet_markdown_tables_and_handles_fallbacks()
    {
        const string shared =
            "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<si><t>Region</t></si><si><t>Revenue</t></si><si><t>EMEA</t></si></sst>";
        const string sheet1 =
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" +
            "<row><c t=\"s\"><v>0</v></c><c t=\"s\"><v>1</v></c></row>" +
            "<row><c t=\"s\"><v>2</v></c><c><v>4200</v></c></row>" +
            "<row><c t=\"inlineStr\"><is><t>APAC</t></is></c></row>" +
            "<row><c t=\"s\"><v>99</v></c></row>" +
            "</sheetData></worksheet>";

        var path = Ooxml(".xlsx", ("xl/sharedStrings.xml", shared), ("xl/worksheets/sheet1.xml", sheet1));
        var content = new OfficeExtractor(preserveStructure: true).Extract(path);

        Assert.Contains("## Sheet 1", content.Text);
        Assert.Contains("| Region | Revenue |\n| --- | --- |\n| EMEA | 4200 |\n| APAC | |", content.Text);

        var sharedOnly = Ooxml(".xlsx", ("xl/sharedStrings.xml", shared));
        Assert.Contains("Region Revenue EMEA", new OfficeExtractor(preserveStructure: true).Extract(sharedOnly).Text);
    }
}
