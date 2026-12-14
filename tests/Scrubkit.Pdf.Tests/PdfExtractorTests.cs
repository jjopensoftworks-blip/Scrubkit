// Copyright © 2026 jjopensoftworks-blip

using System;
using System.IO;
using Scrubkit;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace Scrubkit.Pdf.Tests;

public class PdfExtractorTests
{
    private static string WritePdf(string text)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.AddText(text, 12, new PdfPoint(25, 700), font);

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, builder.Build());
        return path;
    }

    [Theory]
    [InlineData(".pdf", true)]
    [InlineData(".txt", false)]
    [InlineData(".docx", false)]
    public void PdfExtractor_CanHandleExtension_ReturnsExpected(string extension, bool expected)
    {
        var extractor = new PdfExtractor();
        Assert.Equal(expected, extractor.CanHandle(extension));
    }

    [Fact]
    public void ReadOptions_AddPdf_RegistersPdfExtractor()
    {
        var options = new ReadOptions().AddPdf();
        Assert.Contains(options.Extractors, e => e is PdfExtractor);
    }

    [Fact]
    public void Extract_returns_page_text_and_page_count()
    {
        var path = WritePdf("Contact bob@example.com today");
        try
        {
            var content = new PdfExtractor().Extract(path);

            Assert.Contains("bob@example.com", content.Text);
            Assert.Equal("1", content.Metadata["Pages"]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Extract_supports_preserve_structure_and_seekable_or_non_seekable_streams()
    {
        var path = WritePdf("Contact bob@example.com today");
        try
        {
            var extractor = new PdfExtractor();
            var structured = extractor.Extract(path, preserveStructure: true);
            Assert.Contains("## Page 1", structured.Text);
            Assert.Contains("bob@example.com", structured.Text);

            var bytes = File.ReadAllBytes(path);
            using var seekable = new MemoryStream(bytes);
            var fromSeekable = extractor.Extract(seekable, ".pdf", preserveStructure: true);
            Assert.Contains("## Page 1", fromSeekable.Text);

            using var nonSeekable = new NonSeekableReadStream(bytes);
            var fromNonSeekable = extractor.Extract(nonSeekable, ".pdf", preserveStructure: false);
            Assert.Contains("bob@example.com", fromNonSeekable.Text);
        }
        finally { File.Delete(path); }
    }

    private sealed class NonSeekableReadStream : Stream
    {
        private readonly MemoryStream _inner;
        public NonSeekableReadStream(byte[] bytes) => _inner = new MemoryStream(bytes);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
