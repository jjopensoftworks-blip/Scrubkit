// Copyright © 2026 jjopensoftworks-blip

using System.Reflection;
using Scrubkit;
using Xunit;

namespace Scrubkit.Tests;

public class FolderScrubberTests : IDisposable
{
    private readonly string _dir;

    public FolderScrubberTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "scrubkit-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public async Task Missing_root_throws()
    {
        var scrubber = new FolderScrubber();
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => scrubber.ReadAsync(Path.Combine(_dir, "does-not-exist")));
    }

    [Fact]
    public async Task Reads_text_file_and_scrubs_when_redaction_enabled()
    {
        Write("notes.txt", "Contact jane@example.com or 192.168.1.1 for access.");

        var opts = new ReadOptions { Redaction = RedactionLevel.Standard };
        var table = await new FolderScrubber(opts).ReadAsync(_dir);

        var rec = Assert.Single(table);
        Assert.Equal("Text", rec.TypeBucket);
        Assert.True(rec.HasSensitiveData);
        Assert.DoesNotContain("jane@example.com", rec.Text);
        Assert.Contains("[EMAIL]", rec.Text);
    }

    [Fact]
    public async Task Does_not_redact_by_default()
    {
        Write("notes.txt", "Contact jane@example.com or 192.168.1.1 for access.");

        var table = await new FolderScrubber().ReadAsync(_dir);

        var rec = Assert.Single(table);
        Assert.Equal("Text", rec.TypeBucket);
        Assert.False(rec.HasSensitiveData);
        Assert.Contains("jane@example.com", rec.Text);   // returned as-is
    }

    [Fact]
    public async Task Unknown_type_yields_metadata_only_row()
    {
        Write("archive.bin", "binary-ish content with an email a@b.com");

        var table = await new FolderScrubber().ReadAsync(_dir);

        var rec = Assert.Single(table);
        Assert.Equal("Other", rec.TypeBucket);
        Assert.Equal("", rec.Text);            // no extractor => no content
        Assert.False(rec.HasSensitiveData);
    }

    [Fact]
    public async Task Recursion_top_only_ignores_nested_files()
    {
        Write("top.txt", "hello");
        Write(Path.Combine("nested", "deep.txt"), "world");

        var top = await new FolderScrubber(new ReadOptions { Recursion = Recursion.TopOnly }).ReadAsync(_dir);
        var all = await new FolderScrubber(new ReadOptions { Recursion = Recursion.AllNested }).ReadAsync(_dir);

        Assert.Single(top);
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task MaxFiles_caps_the_batch()
    {
        for (int i = 0; i < 5; i++) Write($"f{i}.txt", "x");

        var table = await new FolderScrubber(new ReadOptions { MaxFiles = 3 }).ReadAsync(_dir);

        Assert.Equal(3, table.Count);
    }

    [Fact]
    public async Task Oversized_file_is_skipped_with_warning()
    {
        Write("big.txt", new string('a', 2048));

        var table = await new FolderScrubber(new ReadOptions { MaxBytesPerFile = 1024 }).ReadAsync(_dir);

        var rec = Assert.Single(table);
        Assert.Equal("", rec.Text);
        Assert.Contains(rec.Warnings, w => w.StartsWith("skipped-content"));
    }

    [Fact]
    public async Task Long_text_is_clipped_with_warning()
    {
        Write("long.txt", new string('a', 500));

        var table = await new FolderScrubber(new ReadOptions { MaxTextLength = 100 }).ReadAsync(_dir);

        var rec = Assert.Single(table);
        Assert.Equal(100, rec.Text.Length);
        Assert.Contains("text-clipped", rec.Warnings);
    }

    [Fact]
    public async Task Extractor_that_throws_is_isolated_as_a_warning()
    {
        Write("boom.txt", "content");
        var options = new ReadOptions();
        options.Extractors.Add(new ThrowingExtractor());

        var table = await new FolderScrubber(options).ReadAsync(_dir);

        var rec = Assert.Single(table);
        Assert.Contains(rec.Warnings, w => w.StartsWith("extract-failed"));
        Assert.Equal("", rec.Text);
    }

    private sealed class ThrowingExtractor : IFileExtractor
    {
        public bool CanHandle(string extension) => extension == ".txt";
        public ExtractedContent Extract(string path) => throw new InvalidOperationException("boom");
    }

    [Fact]
    public async Task Registered_extractor_overrides_builtins()
    {
        Write("notes.txt", "original text");
        var options = new ReadOptions();
        options.Extractors.Add(new StubExtractor());

        var table = await new FolderScrubber(options).ReadAsync(_dir);

        Assert.Equal("stubbed", Assert.Single(table).Text);
    }

    private sealed class StubExtractor : IFileExtractor
    {
        public bool CanHandle(string extension) => extension == ".txt";
        public ExtractedContent Extract(string path) =>
            new(new Dictionary<string, string>(), "stubbed");
    }

    [Fact]
    public async Task Custom_redactor_replaces_the_builtin()
    {
        Write("notes.txt", "the secret code");
        var options = new ReadOptions { Redactor = new MarkerRedactor() };

        var rec = Assert.Single(await new FolderScrubber(options).ReadAsync(_dir));

        Assert.Equal("the [REDACTED] code", rec.Text);   // custom redactor ran, not the built-in
        Assert.Equal(1, rec.Redactions["Custom"]);
    }

    private sealed class MarkerRedactor : IRedactor
    {
        public RedactionResult Redact(string text)
        {
            var counts = new Dictionary<string, int>();
            if (text.Contains("secret")) counts["Custom"] = 1;
            return new RedactionResult(text.Replace("secret", "[REDACTED]"), counts);
        }
    }

    [Fact]
    public async Task IncludeExtensions_limits_which_files_are_opened()
    {
        Write("a.txt", "x");
        Write("b.md", "y");
        Write("c.log", "z");
        var options = new ReadOptions();
        options.IncludeExtensions.Add("txt");    // leading dot optional
        options.IncludeExtensions.Add(".md");    // and with the dot

        var table = await new FolderScrubber(options).ReadAsync(_dir);

        Assert.Equal(2, table.Count);
        Assert.All(table, r => Assert.Contains(r.Extension, new[] { ".txt", ".md" }));
    }

    [Fact]
    public async Task Populates_file_record_fields()
    {
        var path = Write(Path.Combine("sub", "Report.TXT"), "hello");   // upper-case extension

        var rec = Assert.Single(await new FolderScrubber().ReadAsync(_dir));

        Assert.Equal(path, rec.Path);
        Assert.Equal("Report.TXT", rec.Name);
        Assert.Equal(".txt", rec.Extension);       // lower-cased with the dot
        Assert.Equal("sub", rec.Folder);           // immediate parent folder name
        Assert.Equal("Text", rec.TypeBucket);
        Assert.Equal(5, rec.SizeBytes);            // "hello"
        Assert.Equal("hello", rec.Text);           // extraction off by default → verbatim
        Assert.True(rec.Modified > DateTime.MinValue);
    }

    [Fact]
    public async Task Empty_folder_returns_empty_table()
    {
        var table = await new FolderScrubber().ReadAsync(_dir);
        Assert.Empty(table);
    }

    [Fact]
    public async Task MaxFiles_zero_means_no_limit()
    {
        for (int i = 0; i < 4; i++) Write($"f{i}.txt", "x");

        var table = await new FolderScrubber(new ReadOptions { MaxFiles = 0 }).ReadAsync(_dir);

        Assert.Equal(4, table.Count);
    }

    [Fact]
    public async Task MaxTextLength_zero_leaves_text_unclipped()
    {
        Write("long.txt", new string('a', 500));

        var table = await new FolderScrubber(new ReadOptions { MaxTextLength = 0 }).ReadAsync(_dir);

        var rec = Assert.Single(table);
        Assert.Equal(500, rec.Text.Length);
        Assert.DoesNotContain("text-clipped", rec.Warnings);
    }

    [Fact]
    public async Task Corrupt_office_file_is_isolated_as_a_warning()
    {
        Write("broken.docx", "this is not a valid OOXML zip");

        var rec = Assert.Single(await new FolderScrubber().ReadAsync(_dir));

        Assert.Contains(rec.Warnings, w => w.StartsWith("extract-failed"));
        Assert.Equal("", rec.Text);
    }

    [Fact]
    public void Stat_failure_is_recorded_as_a_warning()
    {
        // The stat-failed guard fires when a file is enumerable but its metadata can't be
        // read — e.g. a file deleted mid-scan or a broken symlink (whose behaviour differs
        // by OS). That race can't be provoked portably through the public API, so drive the
        // per-file worker directly against a path that doesn't exist: FileInfo.Length then
        // throws and the guard records the warning without crashing the batch.
        var scrubber = new FolderScrubber();
        var readOne = typeof(FolderScrubber).GetMethod(
            "ReadOne", BindingFlags.NonPublic | BindingFlags.Instance)!;

        var ghost = Path.Combine(_dir, "vanished.txt");   // never created
        var rec = (FileRecord)readOne.Invoke(scrubber, new object[] { ghost })!;

        Assert.Contains("stat-failed", rec.Warnings);
        Assert.Equal(0, rec.SizeBytes);
    }

    [Fact]
    public async Task File_over_MaxBytesPerFile_is_skipped_with_warning()
    {
        Write("big.txt", new string('x', 200));
        var options = new ReadOptions { MaxBytesPerFile = 100 };
        var rec = Assert.Single(await new FolderScrubber(options).ReadAsync(_dir));

        Assert.Equal("", rec.Text);
        Assert.Contains(rec.Warnings, w => w.StartsWith("skipped-content"));
    }

    [Fact]
    public void Invalid_exclude_path_is_safely_ignored()
    {
        var options = new ReadOptions();
        options.ExcludePaths.Add("\0invalid_path");
        var scrubber = new FolderScrubber(options);
        Assert.NotNull(scrubber);
    }

    [Fact]
    public async Task MaxTextLength_clips_text_and_records_warning()
    {
        Write("long.txt", new string('a', 50));
        var options = new ReadOptions { MaxTextLength = 10 };
        var rec = Assert.Single(await new FolderScrubber(options).ReadAsync(_dir));

        Assert.Equal(10, rec.Text.Length);
        Assert.Contains("text-clipped", rec.Warnings);
    }

    [Fact]
    public async Task ReadFileAsync_scrubs_single_file_by_path()
    {
        var path = Write(Path.Combine("uploads", "contract.txt"), "Contact alice@example.com for details.");
        var scrubber = new FolderScrubber(new ReadOptions
        {
            Redaction = RedactionLevel.Standard,
            ComputeContentHash = true,
        });

        var rec = await scrubber.ReadFileAsync(path);

        Assert.Equal(path, rec.Path);
        Assert.Equal("contract.txt", rec.Name);
        Assert.Equal("uploads", rec.Folder);
        Assert.Equal("Text", rec.TypeBucket);
        Assert.Contains("[EMAIL]", rec.Text);
        Assert.DoesNotContain("alice@example.com", rec.Text);
        Assert.NotNull(rec.ContentHash);
    }

    [Fact]
    public async Task ReadFileAsync_scrubs_in_memory_stream()
    {
        var payload = System.Text.Encoding.UTF8.GetBytes("<html><body><h1>Report</h1><p>Email bob@example.com</p></body></html>");
        using var stream = new MemoryStream(payload);
        var scrubber = new FolderScrubber(new ReadOptions { Redaction = RedactionLevel.Standard });

        var rec = await scrubber.ReadFileAsync(stream, "blobs/report.html");

        Assert.Equal("blobs/report.html", rec.Path);
        Assert.Equal("report.html", rec.Name);
        Assert.Equal("blobs", rec.Folder);
        Assert.Equal(".html", rec.Extension);
        Assert.Contains("Report", rec.Text);
        Assert.Contains("[EMAIL]", rec.Text);
        Assert.DoesNotContain("bob@example.com", rec.Text);
    }

    [Fact]
    public async Task ReadFileAsync_validates_arguments()
    {
        var scrubber = new FolderScrubber();
        await Assert.ThrowsAsync<ArgumentException>(() => scrubber.ReadFileAsync("   "));
        await Assert.ThrowsAsync<ArgumentNullException>(() => scrubber.ReadFileAsync(null!, "a.txt"));
        using var ms = new MemoryStream();
        await Assert.ThrowsAsync<ArgumentException>(() => scrubber.ReadFileAsync(ms, ""));
    }

    [Fact]
    public void NormalizeLines_collapses_blank_lines_and_trims_horizontal_whitespace()
    {
        Assert.Equal("", FolderScrubber.NormalizeLines("   \r\n\t  "));
        var normalized = FolderScrubber.NormalizeLines("  # Title  \r\n\r\n\r\n  First   line \rSecond\t\tline  \n\n");
        Assert.Equal("# Title\n\nFirst line\nSecond line", normalized);
    }

    [Fact]
    public async Task PreserveStructure_feeds_headings_directly_into_MarkdownSections_chunker()
    {
        const string html =
            "<html><body><h1>Overview</h1><p>Contact alice@example.com.</p>" +
            "<h2>Details</h2><p>Table below:</p>" +
            "<table><tr><th>Item</th><th>Owner</th></tr><tr><td>Key</td><td>bob@example.com</td></tr></table></body></html>";
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(html));

        var scrubber = new FolderScrubber(new ReadOptions
        {
            PreserveStructure = true,
            Redaction = RedactionLevel.Standard,
        });

        var record = await scrubber.ReadFileAsync(stream, "guide.html");
        Assert.Contains("# Overview", record.Text);
        Assert.Contains("## Details", record.Text);
        Assert.Contains("| Item | Owner |", record.Text);
        Assert.DoesNotContain("alice@example.com", record.Text);
        Assert.DoesNotContain("bob@example.com", record.Text);

        var chunks = new Chunker(new ChunkOptions { Mode = ChunkMode.MarkdownSections }).Chunk(record);
        Assert.Equal(2, chunks.Count);
        Assert.Equal("Overview", chunks[0].Metadata["Section"]);
        Assert.Equal("Overview > Details", chunks[1].Metadata["Section"]);
    }

    [Fact]
    public async Task ReadFileAsync_stream_handles_hash_size_limit_unknown_ext_errors_and_rtf_in_memory()
    {
        // 1. RTF + SHA-256 hash in memory
        using var rtfStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(@"{\rtf1\ansi Contact alice@example.com\par Second line}"));
        var scrubber = new FolderScrubber(new ReadOptions
        {
            Redaction = RedactionLevel.Standard,
            ComputeContentHash = true,
            PreserveStructure = true,
        });
        var rtfRec = await scrubber.ReadFileAsync(rtfStream, "notes.rtf");
        Assert.Contains("[EMAIL]", rtfRec.Text);
        Assert.NotNull(rtfRec.ContentHash);
        Assert.Empty(rtfRec.Warnings);

        // 2. Oversized stream -> skipped-content
        var capped = new FolderScrubber(new ReadOptions { MaxBytesPerFile = 5, ComputeContentHash = true });
        using var bigStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("0123456789"));
        var bigRec = await capped.ReadFileAsync(bigStream, "big.yaml");
        Assert.Contains(bigRec.Warnings, w => w.StartsWith("skipped-content:", StringComparison.Ordinal));
        Assert.Null(bigRec.ContentHash);

        // 3. Unknown extension -> metadata-only row
        using var unkStream = new MemoryStream(new byte[] { 1, 2, 3 });
        var unkRec = await scrubber.ReadFileAsync(unkStream, "archive.unknown");
        Assert.Equal("Other", unkRec.TypeBucket);
        Assert.Equal("", unkRec.Text);

        // 4. Corrupt DOCX zip stream -> extract-failed warning, never throws
        using var badZip = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("not a zip"));
        var badRec = await scrubber.ReadFileAsync(badZip, "broken.docx");
        Assert.Contains(badRec.Warnings, w => w.StartsWith("extract-failed:", StringComparison.Ordinal));

        // 5. Valid DOCX stream in memory
        using var docxMs = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(docxMs, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = new StreamWriter(zip.CreateEntry("word/document.xml").Open());
            entry.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>Hello stream docx</w:t></w:r></w:p></w:body></w:document>");
        }
        docxMs.Position = 0;
        var docxRec = await scrubber.ReadFileAsync(docxMs, "memo.docx");
        Assert.Equal("Hello stream docx", docxRec.Text);
        // 6. PlainTextExtractor in-memory stream (.yaml) + default ctor
        Assert.True(new PlainTextExtractor().CanHandle(".yaml"));
        using var yamlStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("owner: alice@example.com"));
        var yamlRec = await scrubber.ReadFileAsync(yamlStream, "config.yaml");
        Assert.Contains("[EMAIL]", yamlRec.Text);
    }

    [Fact]
    public async Task ExtraTextExtensions_and_legacy_path_only_extractor_stream_fallback_work()
    {
        var opts = new ReadOptions { Redaction = RedactionLevel.Standard };
        opts.ExtraTextExtensions.Add(".cs");
        opts.ExtraTextExtensions.Add("env");
        opts.ExtraTextExtensions.Add("   ");
        opts.AddExtractor(new PathOnlyCustomExtractor());

        var scrubber = new FolderScrubber(opts);

        Write("Program.cs", "// Contact dev@example.com");
        Write(".env", "OWNER=ops@example.com");
        var records = await scrubber.ReadAsync(_dir);
        Assert.Equal(2, records.Count);
        Assert.All(records, r => Assert.Contains("[EMAIL]", r.Text));

        using var customStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("payload for jane@example.com"));
        var customRec = await scrubber.ReadFileAsync(customStream, "item.legacycustom");
        Assert.Contains("PATH:", customRec.Text);
        Assert.Contains("[EMAIL]", customRec.Text);
    }

    private sealed class PathOnlyCustomExtractor : IFileExtractor
    {
        public bool CanHandle(string extension) => extension == ".legacycustom";
        public ExtractedContent Extract(string path) =>
            new(new Dictionary<string, string>(), "PATH: " + File.ReadAllText(path));
    }
}
