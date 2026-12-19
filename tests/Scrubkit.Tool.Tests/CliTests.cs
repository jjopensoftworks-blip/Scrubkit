// Copyright © 2026 jjopensoftworks-blip

using Scrubkit;
using Xunit;

namespace Scrubkit.Tool.Tests;

public class CliTests
{
    // ---- Options.Parse ----

    [Fact]
    public void Parses_folder_and_defaults()
    {
        var o = Options.Parse(new[] { "./docs" });
        Assert.Equal("./docs", o.Folder);
        Assert.True(o.Recurse);
        Assert.Equal(RedactionLevel.Off, o.Redaction);
        Assert.Equal(OutputFormat.Csv, o.Format);
        Assert.Null(o.Out);
        Assert.False(o.Hash);
        Assert.True(o.Utc);
    }

    [Theory]
    [InlineData("csv", OutputFormat.Csv)]
    [InlineData("json", OutputFormat.Json)]
    [InlineData("jsonl", OutputFormat.JsonLines)]
    [InlineData("ndjson", OutputFormat.JsonLines)]
    [InlineData("parquet", OutputFormat.Parquet)]
    public void Parses_format(string value, OutputFormat expected)
    {
        Assert.Equal(expected, Options.Parse(new[] { "f", "--format", value }).Format);
        Assert.Equal(expected, Options.Parse(new[] { "f", $"--format={value}" }).Format);
    }

    [Theory]
    [InlineData("out.csv", OutputFormat.Csv)]
    [InlineData("out.json", OutputFormat.Json)]
    [InlineData("out.jsonl", OutputFormat.JsonLines)]
    [InlineData("out.parquet", OutputFormat.Parquet)]
    public void Infers_format_from_out_extension(string file, OutputFormat expected)
    {
        Assert.Equal(expected, Options.Parse(new[] { "f", "--out", file }).Format);
    }

    [Fact]
    public void Explicit_format_wins_over_out_extension()
    {
        var o = Options.Parse(new[] { "f", "--out", "x.csv", "--format", "jsonl" });
        Assert.Equal(OutputFormat.JsonLines, o.Format);
    }

    [Fact]
    public void Redact_flag_defaults_to_standard_and_accepts_a_level()
    {
        Assert.Equal(RedactionLevel.Standard, Options.Parse(new[] { "f", "--redact" }).Redaction);
        Assert.Equal(RedactionLevel.Aggressive, Options.Parse(new[] { "f", "--redact=aggressive" }).Redaction);
        Assert.Equal(RedactionLevel.Standard, Options.Parse(new[] { "f", "--redact=standard" }).Redaction);
    }

    [Fact]
    public void Parses_the_remaining_flags()
    {
        var o = Options.Parse(new[]
        {
            "f", "--no-recurse", "--hash", "--local-time",
            "--include", ".pdf, .docx", "--max-files", "10", "--max-bytes", "2048", "--max-text", "500",
        });
        Assert.False(o.Recurse);
        Assert.True(o.Hash);
        Assert.False(o.Utc);
        Assert.Equal(new[] { ".pdf", ".docx" }, o.Include.ToArray());
        Assert.Equal(10, o.MaxFiles);
        Assert.Equal(2048L, o.MaxBytes);
        Assert.Equal(500, o.MaxText);
    }

    [Fact]
    public void Invalid_args_throw()
    {
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "f", "--format", "xml" }));   // unknown format
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "f", "--redact=weird" }));    // unknown level
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "f", "--bogus" }));           // unknown option
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "f", "--max-files" }));       // missing value
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "f", "--max-files", "-3" })); // negative
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "f", "--max-bytes", "abc" })); // not a number
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "a", "b" }));                 // two positionals
    }

    // ---- Cli.RunAsync (end to end) ----

    private static string MakeFolder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "scrubkit-cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "a.txt"), "Email jane@example.com and card 4111111111111111.");
        return dir;
    }

    [Fact]
    public async Task Help_and_version_and_no_args_return_zero()
    {
        Assert.Equal(0, await Cli.RunAsync(new[] { "--help" }));
        Assert.Equal(0, await Cli.RunAsync(new[] { "-v" }));
        Assert.Equal(0, await Cli.RunAsync(Array.Empty<string>()));
    }

    [Fact]
    public async Task Unknown_command_and_bad_usage_return_one()
    {
        Assert.Equal(1, await Cli.RunAsync(new[] { "frobnicate" }));
        Assert.Equal(1, await Cli.RunAsync(new[] { "scan" }));                            // no folder
        Assert.Equal(1, await Cli.RunAsync(new[] { "scan", "x", "--format", "parquet" })); // parquet needs --out
        Assert.Equal(1, await Cli.RunAsync(new[] { "scan", "x", "--nope" }));             // bad option
    }

    [Fact]
    public async Task Missing_folder_returns_one()
    {
        var missing = Path.Combine(Path.GetTempPath(), "scrubkit-nope-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(1, await Cli.RunAsync(new[] { "scan", missing }));
    }

    [Fact]
    public async Task Scan_writes_redacted_jsonl_to_a_file()
    {
        var dir = MakeFolder();
        var outFile = Path.Combine(dir, "out.jsonl");
        try
        {
            var code = await Cli.RunAsync(new[] { "scan", dir, "--redact", "--out", outFile });
            Assert.Equal(0, code);

            var lines = File.ReadAllLines(outFile);
            var line = Assert.Single(lines);
            Assert.Contains("[EMAIL]", line);
            Assert.Contains("[CARD]", line);
            Assert.DoesNotContain("jane@example.com", line);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Parses_incremental_options()
    {
        var o = Options.Parse(new[] { "f", "--since", "old.txt", "--manifest", "new.txt" });
        Assert.Equal("old.txt", o.Since);
        Assert.Equal("new.txt", o.Manifest);
    }

    [Fact]
    public async Task Incremental_scan_emits_only_changed_and_writes_a_bom_free_manifest()
    {
        var dir = MakeFolder();   // one file: a.txt
        // Outputs live outside the scanned folder, so a run never re-ingests them.
        var outDir = Path.Combine(Path.GetTempPath(), "scrubkit-out-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);
        var manifest = Path.Combine(outDir, "state.txt");
        var out1 = Path.Combine(outDir, "d1.jsonl");
        var out2 = Path.Combine(outDir, "d2.jsonl");
        try
        {
            // First run: no baseline yet → everything is "changed", manifest written.
            Assert.Equal(0, await Cli.RunAsync(new[] { "scan", dir, "--since", manifest, "--manifest", manifest, "--out", out1 }));
            Assert.Single(File.ReadAllLines(out1));
            Assert.True(File.Exists(manifest));

            // Manifest must not start with a UTF-8 BOM.
            var bom = new byte[3];
            using (var fs = File.OpenRead(manifest)) { _ = fs.Read(bom, 0, 3); }
            Assert.False(bom[0] == 0xEF && bom[1] == 0xBB && bom[2] == 0xBF, "manifest should have no BOM");

            // Second run, nothing changed → empty delta.
            Assert.Equal(0, await Cli.RunAsync(new[] { "scan", dir, "--since", manifest, "--out", out2 }));
            Assert.Empty(File.ReadAllText(out2).Trim());

            // Add a file → only it appears in the delta.
            File.WriteAllText(Path.Combine(dir, "b.txt"), "new file with jane@example.com");
            var out3 = Path.Combine(outDir, "d3.jsonl");
            Assert.Equal(0, await Cli.RunAsync(new[] { "scan", dir, "--since", manifest, "--out", out3 }));
            var line = Assert.Single(File.ReadAllLines(out3));
            Assert.Contains("b.txt", line);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
            Directory.Delete(outDir, recursive: true);
        }
    }

    [Fact]
    public async Task Manifest_written_on_a_full_scan_too()
    {
        var dir = MakeFolder();
        var manifest = Path.Combine(dir, "state.txt");
        try
        {
            Assert.Equal(0, await Cli.RunAsync(new[] { "scan", dir, "--manifest", manifest, "--out", Path.Combine(dir, "o.csv") }));
            var reloaded = Manifest.Load(new StringReader(File.ReadAllText(manifest)));
            Assert.Equal(1, reloaded.Count);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Parses_rules_option()
    {
        Assert.Equal("r.json", Options.Parse(new[] { "f", "--rules", "r.json" }).Rules);
    }

    [Fact]
    public async Task Rules_file_applies_custom_rules_and_implies_redaction()
    {
        var dir = MakeFolder();   // a.txt: email + card
        File.WriteAllText(Path.Combine(dir, "note.txt"), "Employee E123456 on duty");
        var aux = Path.Combine(Path.GetTempPath(), "scrubkit-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(aux);
        var rules = Path.Combine(aux, "rules.json");
        var outFile = Path.Combine(aux, "o.jsonl");
        File.WriteAllText(rules, "{\"rules\":[{\"category\":\"EmployeeId\",\"pattern\":\"E[0-9]{6}\",\"token\":\"[EMP]\"}]}");
        try
        {
            var code = await Cli.RunAsync(new[] { "scan", dir, "--rules", rules, "--out", outFile });
            Assert.Equal(0, code);

            var text = File.ReadAllText(outFile);
            Assert.Contains("[EMP]", text);          // custom rule applied
            Assert.DoesNotContain("E123456", text);
            Assert.Contains("[EMAIL]", text);        // --rules implied redaction, so built-ins ran too
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
            Directory.Delete(aux, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_or_invalid_rules_file_returns_one()
    {
        var dir = MakeFolder();
        var aux = Path.Combine(Path.GetTempPath(), "scrubkit-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(aux);
        var badRegex = Path.Combine(aux, "bad.json");
        File.WriteAllText(badRegex, "{\"rules\":[{\"category\":\"Bad\",\"pattern\":\"(\"}]}");
        try
        {
            Assert.Equal(1, await Cli.RunAsync(new[] { "scan", dir, "--rules", Path.Combine(aux, "missing.json") }));
            Assert.Equal(1, await Cli.RunAsync(new[] { "scan", dir, "--rules", badRegex }));   // invalid regex
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
            Directory.Delete(aux, recursive: true);
        }
    }

    [Fact]
    public async Task Rules_file_enables_stable_tokens_and_reveal_last()
    {
        var dir = MakeFolder();   // a.txt: "Email jane@example.com and card 4111111111111111."
        var aux = Path.Combine(Path.GetTempPath(), "scrubkit-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(aux);
        var rules = Path.Combine(aux, "rules.json");
        var outFile = Path.Combine(aux, "o.jsonl");
        File.WriteAllText(rules, "{\"stableTokens\":true,\"revealLast\":{\"Card\":4}}");
        try
        {
            var code = await Cli.RunAsync(new[] { "scan", dir, "--rules", rules, "--out", outFile });
            Assert.Equal(0, code);

            var text = File.ReadAllText(outFile);
            Assert.Matches(@"\[EMAIL_[0-9a-f]{8}\]", text);   // stable token
            Assert.Contains("************1111", text);         // format-preserving card mask
            Assert.DoesNotContain("jane@example.com", text);
            Assert.DoesNotContain("4111111111111111", text);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
            Directory.Delete(aux, recursive: true);
        }
    }

    [Fact]
    public async Task Scan_writes_parquet_file()
    {
        var dir = MakeFolder();
        var outFile = Path.Combine(dir, "out.parquet");
        try
        {
            var code = await Cli.RunAsync(new[] { "scan", dir, "--format", "parquet", "--out", outFile });
            Assert.Equal(0, code);
            Assert.True(new FileInfo(outFile).Length > 0);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task FailOnRedaction_returns_two_when_pii_found_and_zero_when_clean()
    {
        var piiDir = MakeFolder();
        var cleanDir = Path.Combine(Path.GetTempPath(), "scrubkit-clean-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cleanDir);
        File.WriteAllText(Path.Combine(cleanDir, "clean.txt"), "Completely safe public documentation text.");
        try
        {
            Assert.Equal(2, await Cli.RunAsync(new[] { "scan", piiDir, "--fail-on-redaction" }));
            Assert.Equal(0, await Cli.RunAsync(new[] { "scan", cleanDir, "--fail-on-redaction" }));
        }
        finally
        {
            Directory.Delete(piiDir, recursive: true);
            Directory.Delete(cleanDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("secrets")]
    [InlineData("pci")]
    [InlineData("gdpr")]
    [InlineData("hipaa")]
    public async Task Preset_option_runs_end_to_end(string preset)
    {
        var dir = MakeFolder();
        try
        {
            Assert.Equal(0, await Cli.RunAsync(new[] { "scan", dir, "--preset", preset }));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Unknown_preset_throws()
    {
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "f", "--preset", "invalid" }));
    }

    [Fact]
    public async Task PreserveStructure_and_SummaryJson_write_audit_report_without_self_ingestion()
    {
        var dir = Path.Combine(Path.GetTempPath(), "scrubkit-cli-struct-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "page.html"),
            "<h1>Security</h1><p>Email jane@example.com</p><table><tr><th>Col</th></tr><tr><td>Val</td></tr></table>");
        var outJsonl = Path.Combine(dir, "out.jsonl");
        var summaryPath = Path.Combine(dir, "summary.json");

        try
        {
            var code = await Cli.RunAsync(new[]
            {
                "scan", dir, "--redact", "--preserve-structure",
                "--out", outJsonl, "--summary-json", summaryPath,
            });
            Assert.Equal(0, code);

            var outText = File.ReadAllText(outJsonl);
            Assert.Contains("# Security", outText);
            Assert.Contains("| Col |", outText);
            Assert.Contains("[EMAIL]", outText);

            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(summaryPath));
            var root = doc.RootElement;
            Assert.Equal(1, root.GetProperty("filesScanned").GetInt32());
            Assert.Equal(1, root.GetProperty("totalRedactions").GetInt32());
            Assert.Equal(1, root.GetProperty("redactionsByCategory").GetProperty("Email").GetInt32());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Scan_extracts_outlook_msg_and_legacy_office_out_of_the_box()
    {
        var dir = Path.Combine(Path.GetTempPath(), "scrubkit-cli-ole-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var outJsonl = Path.Combine(dir, "out.jsonl");

        File.WriteAllBytes(
            Path.Combine(dir, "mail.msg"),
            BuildMiniCompoundFile(
                ("__substg1.0_0037001F", System.Text.Encoding.Unicode.GetBytes("CLI Msg Subject")),
                ("__substg1.0_1000001F", System.Text.Encoding.Unicode.GetBytes("Contact jane@example.com today."))));

        File.WriteAllBytes(
            Path.Combine(dir, "deck.ppt"),
            BuildMiniCompoundFile(("PowerPoint Document", BuildMiniPptDocument("Legacy slide content"))));

        try
        {
            var code = await Cli.RunAsync(new[] { "scan", dir, "--redact", "--out", outJsonl });
            Assert.Equal(0, code);

            var lines = File.ReadAllLines(outJsonl);
            Assert.Equal(2, lines.Length);

            var joined = string.Join("\n", lines);
            Assert.Contains("CLI Msg Subject", joined);
            Assert.Contains("[EMAIL]", joined);
            Assert.DoesNotContain("jane@example.com", joined);
            Assert.Contains("Legacy slide content", joined);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Ext_and_Sarif_options_scan_custom_extensions_and_emit_valid_sarif_2_1_0()
    {
        var dir = Path.Combine(Path.GetTempPath(), "scrubkit-cli-sarif-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        File.WriteAllText(
            Path.Combine(dir, "src", "App.cs"),
            "// Contact bob@example.com and token AKIAIOSFODNN7EXAMPLE");
        File.WriteAllText(
            Path.Combine(dir, "config.yaml"),
            "owner: alice@example.com");

        var outJsonl = Path.Combine(dir, "out.jsonl");
        var sarifPath = Path.Combine(dir, "findings.sarif");

        try
        {
            var code = await Cli.RunAsync(new[]
            {
                "scan", dir, "--redact", "--ext", ".cs,.env",
                "--out", outJsonl, "--sarif", sarifPath,
            });
            Assert.Equal(0, code);

            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(sarifPath));
            var root = doc.RootElement;
            Assert.Equal("2.1.0", root.GetProperty("version").GetString());

            var run = Assert.Single(root.GetProperty("runs").EnumerateArray());
            var driver = run.GetProperty("tool").GetProperty("driver");
            Assert.Equal("Scrubkit", driver.GetProperty("name").GetString());

            var rules = driver.GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("id").GetString()).ToList();
            Assert.Contains("SCRUBKIT/ApiKey", rules);
            Assert.Contains("SCRUBKIT/Email", rules);

            var results = run.GetProperty("results").EnumerateArray().ToList();
            Assert.Equal(3, results.Count); // App.cs (ApiKey + Email) + config.yaml (Email)
            Assert.Contains(results, r =>
                r.GetProperty("ruleId").GetString() == "SCRUBKIT/ApiKey" &&
                r.GetProperty("level").GetString() == "error" &&
                r.GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("uri").GetString() == "src/App.cs");
            Assert.Contains(results, r =>
                r.GetProperty("ruleId").GetString() == "SCRUBKIT/Email" &&
                r.GetProperty("level").GetString() == "warning" &&
                r.GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("uri").GetString() == "config.yaml");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task VerifyHash_flag_skips_timestamp_touched_unchanged_file_on_incremental_scan()
    {
        var dir = MakeFolder();
        var outDir = Path.Combine(Path.GetTempPath(), "scrubkit-vh-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);
        var manifest = Path.Combine(outDir, "state.txt");
        var out1 = Path.Combine(outDir, "d1.jsonl");
        var out2 = Path.Combine(outDir, "d2.jsonl");

        try
        {
            var parsed = Options.Parse(new[] { dir, "--verify-hash" });
            Assert.True(parsed.VerifyHash);
            Assert.True(parsed.Hash);

            Assert.Equal(0, await Cli.RunAsync(new[] { "scan", dir, "--verify-hash", "--manifest", manifest, "--out", out1 }));
            Assert.Single(File.ReadAllLines(out1));

            // Touch timestamp on a.txt without changing contents -> --verify-hash skips re-extraction!
            File.SetLastWriteTimeUtc(Path.Combine(dir, "a.txt"), DateTime.UtcNow.AddSeconds(15));
            Assert.Equal(0, await Cli.RunAsync(new[] { "scan", dir, "--since", manifest, "--verify-hash", "--manifest", manifest, "--out", out2 }));
            Assert.Empty(File.ReadAllText(out2).Trim());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
            Directory.Delete(outDir, recursive: true);
        }
    }

    private static byte[] BuildMiniPptDocument(string asciiText)
    {
        var textBytes = System.Text.Encoding.ASCII.GetBytes(asciiText);
        var atom = new byte[8 + textBytes.Length];
        BitConverter.GetBytes((ushort)0x0000).CopyTo(atom, 0);
        BitConverter.GetBytes((ushort)0x0FA8).CopyTo(atom, 2); // TextBytesAtom
        BitConverter.GetBytes((uint)textBytes.Length).CopyTo(atom, 4);
        textBytes.CopyTo(atom, 8);

        var doc = new byte[8 + atom.Length];
        BitConverter.GetBytes((ushort)0x000F).CopyTo(doc, 0); // container
        BitConverter.GetBytes((ushort)0x03E8).CopyTo(doc, 2); // DocumentContainer
        BitConverter.GetBytes((uint)atom.Length).CopyTo(doc, 4);
        atom.CopyTo(doc, 8);
        return doc;
    }

    private static byte[] BuildMiniCompoundFile(params (string Name, byte[] Data)[] streams)
    {
        const uint EndOfChain = 0xFFFFFFFE;
        const uint FreeSect = 0xFFFFFFFF;
        const uint NoStream = 0xFFFFFFFF;
        const int Sector = 512;
        const int MiniSector = 64;

        using var mini = new MemoryStream();
        var miniFat = new List<uint>();
        var starts = new List<uint>();
        foreach (var (_, data) in streams)
        {
            var sectors = Math.Max(1, (data.Length + MiniSector - 1) / MiniSector);
            starts.Add((uint)miniFat.Count);
            for (var i = 0; i < sectors; i++)
                miniFat.Add(i == sectors - 1 ? EndOfChain : (uint)(miniFat.Count + 1));
            mini.Write(data, 0, data.Length);
            var pad = sectors * MiniSector - data.Length;
            if (pad > 0) mini.Write(new byte[pad], 0, pad);
        }
        var miniStream = mini.ToArray();

        var numEntries = streams.Length + 1;
        var dirSectors = (numEntries + 3) / 4;
        var dir = new byte[dirSectors * Sector];

        var firstDir = 1u;
        var firstMiniFat = firstDir + (uint)dirSectors;
        var firstMiniStream = firstMiniFat + 1;
        var miniStreamSectors = Math.Max(1, (miniStream.Length + Sector - 1) / Sector);

        WriteDirEntry(dir, 0, "Root Entry", 5, firstMiniStream, (ulong)miniStream.Length);
        for (var i = 0; i < streams.Length; i++)
            WriteDirEntry(dir, i + 1, streams[i].Name, 2, starts[i], (ulong)streams[i].Data.Length);

        var fat = new uint[Sector / 4];
        for (var i = 0; i < fat.Length; i++) fat[i] = FreeSect;
        fat[0] = 0xFFFFFFFD;
        for (var i = 0; i < dirSectors; i++)
            fat[firstDir + i] = i == dirSectors - 1 ? EndOfChain : firstDir + (uint)i + 1;
        fat[firstMiniFat] = EndOfChain;
        for (var i = 0; i < miniStreamSectors; i++)
            fat[firstMiniStream + i] = i == miniStreamSectors - 1 ? EndOfChain : firstMiniStream + (uint)i + 1;

        var miniFatSector = new uint[Sector / 4];
        for (var i = 0; i < miniFatSector.Length; i++)
            miniFatSector[i] = i < miniFat.Count ? miniFat[i] : FreeSect;

        var header = new byte[Sector];
        BitConverter.GetBytes(0xE11AB1A1E011CFD0UL).CopyTo(header, 0);
        header[26] = 0x03; header[28] = 0xFE; header[29] = 0xFF;
        header[30] = 0x09; header[32] = 0x06;
        BitConverter.GetBytes(1u).CopyTo(header, 44);
        BitConverter.GetBytes(firstDir).CopyTo(header, 48);
        BitConverter.GetBytes(4096u).CopyTo(header, 56);
        BitConverter.GetBytes(firstMiniFat).CopyTo(header, 60);
        BitConverter.GetBytes(1u).CopyTo(header, 64);
        BitConverter.GetBytes(EndOfChain).CopyTo(header, 68);
        BitConverter.GetBytes(0u).CopyTo(header, 72);
        BitConverter.GetBytes(0u).CopyTo(header, 76);
        for (var i = 1; i < 109; i++)
            BitConverter.GetBytes(FreeSect).CopyTo(header, 76 + i * 4);

        using var file = new MemoryStream();
        file.Write(header, 0, Sector);
        WriteUints(file, fat);
        file.Write(dir, 0, dir.Length);
        WriteUints(file, miniFatSector);
        var padded = new byte[miniStreamSectors * Sector];
        Array.Copy(miniStream, padded, miniStream.Length);
        file.Write(padded, 0, padded.Length);
        return file.ToArray();

        static void WriteDirEntry(byte[] d, int index, string name, byte type, uint start, ulong size)
        {
            var b = index * 128;
            var nb = System.Text.Encoding.Unicode.GetBytes(name);
            Array.Copy(nb, 0, d, b, nb.Length);
            BitConverter.GetBytes((ushort)(nb.Length + 2)).CopyTo(d, b + 64);
            d[b + 66] = type;
            d[b + 67] = 1;
            BitConverter.GetBytes(NoStream).CopyTo(d, b + 68);
            BitConverter.GetBytes(NoStream).CopyTo(d, b + 72);
            BitConverter.GetBytes(NoStream).CopyTo(d, b + 76);
            BitConverter.GetBytes(start).CopyTo(d, b + 116);
            BitConverter.GetBytes(size).CopyTo(d, b + 120);
        }

        static void WriteUints(Stream s, uint[] values)
        {
            foreach (var v in values) s.Write(BitConverter.GetBytes(v), 0, 4);
        }
    }
}
