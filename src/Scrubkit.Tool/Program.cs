// Copyright © 2026 jjopensoftworks-blip

using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Scrubkit;

// scrubkit — the Scrubkit command-line tool.
//
//   scrubkit scan <folder> [options]
//
// Walks a folder, extracts text + metadata, optionally redacts PII/secrets, and writes a
// CSV / JSON / JSON Lines / Parquet table. Progress + a summary go to stderr; the table goes
// to stdout (or --out). Fully offline. Exit code 0 on success, 1 on a usage/IO error.

return await Cli.RunAsync(args);

internal static class Cli
{
    // UTF-8 without a BOM — the right default for the machine-readable files we emit
    // (CSV / JSON / JSON Lines / manifest); a leading BOM trips many parsers.
    private static readonly System.Text.Encoding Utf8NoBom = new System.Text.UTF8Encoding(false);

    public static async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintHelp();
            return 0;
        }

        if (args[0] is "--version" or "-v")
        {
            Console.WriteLine(Version());
            return 0;
        }

        if (!string.Equals(args[0], "scan", StringComparison.OrdinalIgnoreCase))
        {
            Error($"unknown command '{args[0]}'. Try 'scrubkit --help'.");
            return 1;
        }

        Options opts;
        try
        {
            opts = Options.Parse(args.Skip(1).ToArray());
        }
        catch (ArgumentException ex)
        {
            Error(ex.Message);
            Console.Error.WriteLine("Try 'scrubkit --help'.");
            return 1;
        }

        if (opts.Folder is null)
        {
            Error("no folder given. Usage: scrubkit scan <folder> [options].");
            return 1;
        }

        if (opts.Format == OutputFormat.Parquet && opts.Out is null)
        {
            Error("--format parquet needs --out <file> (Parquet is a binary file, not stdout).");
            return 1;
        }

        return await ScanAsync(opts);
    }

    private static async Task<int> ScanAsync(Options opts)
    {
        // A --rules file builds a configured StandardRedactor (custom rules + allow/deny/disable),
        // which takes precedence over the plain --redact level. Loading errors are usage errors.
        IRedactor? rulesRedactor = null;
        if (opts.Rules is not null)
        {
            try { rulesRedactor = BuildRedactorFromRules(opts.Rules, opts.Redaction); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                          or System.Text.Json.JsonException or ArgumentException)
            {
                Error($"could not load rules from '{opts.Rules}': {ex.Message}");
                return 1;
            }
        }
        else if (opts.Preset is not null)
        {
            rulesRedactor = new StandardRedactor(opts.Preset);
        }

        var readOptions = new ReadOptions
        {
            Recursion = opts.Recurse ? Recursion.AllNested : Recursion.TopOnly,
            ComputeContentHash = opts.Hash || opts.VerifyHash,
            VerifyHashOnTimestampChange = opts.VerifyHash,
            PreserveStructure = opts.PreserveStructure,
        };
        if (rulesRedactor is not null) readOptions.Redactor = rulesRedactor;
        else readOptions.Redaction = opts.Redaction;
        if (opts.MaxFiles is { } mf) readOptions.MaxFiles = mf;
        if (opts.MaxBytes is { } mb) readOptions.MaxBytesPerFile = mb;
        if (opts.MaxText is { } mt) readOptions.MaxTextLength = mt;
        foreach (var ext in opts.Include) readOptions.IncludeExtensions.Add(ext);
        foreach (var ext in opts.ExtraExtensions) readOptions.ExtraTextExtensions.Add(ext);

        // Never let the scan ingest its own output / manifest / summary / SARIF if written inside the folder.
        if (opts.Out is not null) readOptions.ExcludePaths.Add(opts.Out);
        if (opts.Manifest is not null) readOptions.ExcludePaths.Add(opts.Manifest);
        if (opts.SummaryJson is not null) readOptions.ExcludePaths.Add(opts.SummaryJson);
        if (opts.Sarif is not null) readOptions.ExcludePaths.Add(opts.Sarif);

        // Register every add-on extractor so the CLI handles the whole format family.
        readOptions.AddPdf()
                   .AddImages()
                   .AddEmail()
                   .AddOpenDocument()
                   .AddEpub()
                   .AddLegacyOffice();

        var scrubber = new FolderScrubber(readOptions);

        IReadOnlyList<FileRecord> records;
        Manifest? manifest = null;
        var removed = 0;
        try
        {
            if (opts.Since is not null)
            {
                // Incremental: extract only what changed since the baseline manifest.
                var baseline = LoadBaseline(opts.Since);
                var result = await scrubber.ReadChangesAsync(opts.Folder!, baseline);
                records = result.Changed;
                removed = result.Removed.Count;
                manifest = result.Manifest;   // complete (changed + carried-forward unchanged)
            }
            else
            {
                var list = new List<FileRecord>();
                await foreach (var record in scrubber.ReadStreamAsync(opts.Folder!))
                {
                    list.Add(record);
                    if (list.Count % 50 == 0)
                        Console.Error.Write($"\r  scanned {list.Count} files…");
                }
                records = list;
                if (opts.Manifest is not null) manifest = Manifest.From(records);
            }
        }
        catch (DirectoryNotFoundException)
        {
            Error($"folder not found: {opts.Folder}");
            return 1;
        }

        try
        {
            await WriteAsync(records, opts);
            if (opts.Manifest is not null && manifest is not null)
            {
                using var mw = new StreamWriter(opts.Manifest, append: false, Utf8NoBom);
                manifest.Save(mw);
            }
            if (opts.SummaryJson is not null)
            {
                WriteSummaryJson(opts.SummaryJson, records, removed);
            }
            if (opts.Sarif is not null)
            {
                WriteSarif(opts.Sarif, opts.Folder!, records);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error($"could not write output: {ex.Message}");
            return 1;
        }

        var redactionTotal = records.Sum(r => r.Redactions.Values.Sum());
        var withWarnings = records.Count(r => r.Warnings.Count > 0);
        var label = opts.Since is null ? "file(s)" : "changed file(s)";
        Console.Error.Write("\r");   // clear the progress line
        Console.Error.WriteLine(
            $"Done: {records.Count} {label}, {redactionTotal} value(s) redacted, {withWarnings} with warnings" +
            (opts.Since is null ? "" : $", {removed} removed") +
            (opts.Out is null ? "." : $" → {opts.Out}.") +
            (opts.Manifest is not null ? $" Manifest → {opts.Manifest}." : "") +
            (opts.SummaryJson is not null ? $" Summary → {opts.SummaryJson}." : "") +
            (opts.Sarif is not null ? $" SARIF → {opts.Sarif}." : ""));
        return opts.FailOnRedaction && redactionTotal > 0 ? 2 : 0;
    }

    private static void WriteSummaryJson(string path, IReadOnlyList<FileRecord> records, int removed)
    {
        var byCategory = new SortedDictionary<string, int>(StringComparer.Ordinal);
        long totalBytes = 0;
        int totalRedactions = 0;
        int withWarnings = 0;

        foreach (var r in records)
        {
            totalBytes += r.SizeBytes;
            if (r.Warnings.Count > 0) withWarnings++;
            foreach (var kv in r.Redactions)
            {
                totalRedactions += kv.Value;
                byCategory[kv.Key] = (byCategory.TryGetValue(kv.Key, out var cur) ? cur : 0) + kv.Value;
            }
        }

        var summary = new SummaryDto
        {
            FilesScanned = records.Count,
            FilesWithWarnings = withWarnings,
            FilesRemoved = removed,
            TotalBytes = totalBytes,
            TotalRedactions = totalRedactions,
            RedactionsByCategory = byCategory,
        };

        var json = JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json + "\n", Utf8NoBom);
    }

    private sealed class SummaryDto
    {
        [JsonPropertyName("filesScanned")]
        public int FilesScanned { get; set; }

        [JsonPropertyName("filesWithWarnings")]
        public int FilesWithWarnings { get; set; }

        [JsonPropertyName("filesRemoved")]
        public int FilesRemoved { get; set; }

        [JsonPropertyName("totalBytes")]
        public long TotalBytes { get; set; }

        [JsonPropertyName("totalRedactions")]
        public int TotalRedactions { get; set; }

        [JsonPropertyName("redactionsByCategory")]
        public SortedDictionary<string, int> RedactionsByCategory { get; set; } = new(StringComparer.Ordinal);
    }

    private static void WriteSarif(string path, string rootFolder, IReadOnlyList<FileRecord> records)
    {
        var categories = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var r in records)
            foreach (var kv in r.Redactions)
                if (kv.Value > 0) categories.Add(kv.Key);

        string fullRoot;
        try { fullRoot = Path.GetFullPath(rootFolder); } catch { fullRoot = rootFolder; }

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true });

        w.WriteStartObject();
        w.WriteString("$schema", "https://json.schemastore.org/sarif-2.1.0.json");
        w.WriteString("version", "2.1.0");
        w.WriteStartArray("runs");
        w.WriteStartObject();

        w.WriteStartObject("tool");
        w.WriteStartObject("driver");
        w.WriteString("name", "Scrubkit");
        w.WriteString("informationUri", "https://jjopensoftworks-blip.github.io/Scrubkit/");
        w.WriteString("version", CleanSemVer(Version()));
        w.WriteStartArray("rules");
        foreach (var cat in categories)
        {
            w.WriteStartObject();
            w.WriteString("id", "SCRUBKIT/" + cat);
            w.WriteString("name", cat);
            w.WriteStartObject("shortDescription");
            w.WriteString("text", $"Sensitive {cat} value detected.");
            w.WriteEndObject();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
        w.WriteEndObject();

        w.WriteStartArray("results");
        foreach (var r in records)
        {
            if (r.Redactions.Count == 0) continue;
            var uri = ToRelativeUri(fullRoot, r.Path);
            foreach (var kv in r.Redactions.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (kv.Value <= 0) continue;
                w.WriteStartObject();
                w.WriteString("ruleId", "SCRUBKIT/" + kv.Key);
                w.WriteString("level", IsSecretCategory(kv.Key) ? "error" : "warning");
                w.WriteStartObject("message");
                w.WriteString("text", $"Redacted {kv.Value} {kv.Key} value(s) in '{uri}'.");
                w.WriteEndObject();
                w.WriteStartArray("locations");
                w.WriteStartObject();
                w.WriteStartObject("physicalLocation");
                w.WriteStartObject("artifactLocation");
                w.WriteString("uri", uri);
                w.WriteString("uriBaseId", "%SRCROOT%");
                w.WriteEndObject();
                w.WriteStartObject("region");
                w.WriteNumber("startLine", 1);
                w.WriteEndObject();
                w.WriteEndObject();
                w.WriteEndObject();
                w.WriteEndArray();
                w.WriteEndObject();
            }
        }
        w.WriteEndArray();

        w.WriteEndObject();
        w.WriteEndArray();
        w.WriteEndObject();
        w.Flush();
        fs.WriteByte((byte)'\n');
    }

    private static bool IsSecretCategory(string category) =>
        category is RedactionCategories.PrivateKey
            or RedactionCategories.ApiKey
            or RedactionCategories.Jwt
            or RedactionCategories.ConnectionString
            or RedactionCategories.Secret;

    private static string CleanSemVer(string v)
    {
        var plus = v.IndexOf('+');
        return plus >= 0 ? v[..plus] : v;
    }

    private static string ToRelativeUri(string fullRoot, string filePath)
    {
        try
        {
            var rel = Path.GetRelativePath(fullRoot, Path.GetFullPath(filePath)).Replace('\\', '/');
            return rel.StartsWith("./", StringComparison.Ordinal) ? rel[2..] : rel;
        }
        catch
        {
            return filePath.Replace('\\', '/');
        }
    }

    // Load the baseline manifest for an incremental run. A missing file is not an error — it
    // means "first run": treat every file as new.
    private static Manifest LoadBaseline(string path)
    {
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"scrubkit: no baseline at '{path}' — treating every file as new.");
            return Manifest.Empty;
        }
        using var reader = new StreamReader(path, System.Text.Encoding.UTF8);
        return Manifest.Load(reader);
    }

    // Build a StandardRedactor from a JSON rules file. Throws IOException / JsonException /
    // ArgumentException (bad regex) on a problem — the caller turns those into a usage error.
    private static IRedactor BuildRedactorFromRules(string path, RedactionLevel level)
    {
        var cfg = JsonSerializer.Deserialize<RulesConfig>(
                      File.ReadAllText(path),
                      new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                  ?? new RulesConfig();

        // --rules implies redaction; keep an explicit --redact=aggressive if given.
        var options = new StandardRedactorOptions
        {
            Level = level == RedactionLevel.Off ? RedactionLevel.Standard : level,
        };
        foreach (var r in cfg.Rules ?? new())
            options.CustomRules.Add(new CustomRedactionRule
            {
                Category = r.Category ?? "",
                Pattern = r.Pattern ?? "",
                Token = r.Token,
                IgnoreCase = r.IgnoreCase,
            });
        foreach (var a in cfg.Allow ?? new()) options.AllowList.Add(a);
        foreach (var d in cfg.Deny ?? new()) options.DenyTerms.Add(d);
        foreach (var c in cfg.Disable ?? new()) options.DisabledCategories.Add(c);

        // De-identification: stable per-value tokens and/or per-category format-preserving masks.
        options.StableTokens = cfg.StableTokens;
        options.TokenSalt = cfg.TokenSalt;
        if (!string.IsNullOrEmpty(cfg.MaskChar)) options.MaskChar = cfg.MaskChar![0];
        foreach (var kv in cfg.RevealLast ?? new()) options.RevealLast[kv.Key] = kv.Value;

        return new StandardRedactor(options);   // validates the rules (throws on a bad regex)
    }

    private sealed class RulesConfig
    {
        public List<RuleDto>? Rules { get; set; }
        public List<string>? Allow { get; set; }
        public List<string>? Deny { get; set; }
        public List<string>? Disable { get; set; }
        public bool StableTokens { get; set; }
        public string? TokenSalt { get; set; }
        public Dictionary<string, int>? RevealLast { get; set; }
        public string? MaskChar { get; set; }
    }

    private sealed class RuleDto
    {
        public string? Category { get; set; }
        public string? Pattern { get; set; }
        public string? Token { get; set; }
        public bool IgnoreCase { get; set; }
    }

    private static async Task WriteAsync(IReadOnlyList<FileRecord> records, Options opts)
    {
        if (opts.Format == OutputFormat.Parquet)
        {
            await ParquetTableWriter.WriteFileAsync(records, opts.Out!);
            return;
        }

        TextWriter writer = opts.Out is null
            ? Console.Out
            : new StreamWriter(opts.Out, append: false, Utf8NoBom);
        try
        {
            switch (opts.Format)
            {
                case OutputFormat.Csv: TableWriter.WriteCsv(records, writer, opts.Utc); break;
                case OutputFormat.Json: TableWriter.WriteJson(records, writer, opts.Utc); break;
                default: TableWriter.WriteJsonLines(records, writer, opts.Utc); break;   // JsonLines
            }
        }
        finally
        {
            if (opts.Out is not null) writer.Dispose();   // don't close Console.Out
        }
    }

    private static bool IsHelp(string arg) => arg is "--help" or "-h" or "-?" or "help";

    private static void Error(string message) => Console.Error.WriteLine($"scrubkit: {message}");

    private static string Version() =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";

    private static void PrintHelp()
    {
        Console.WriteLine(
$@"scrubkit {Version()} — offline text + metadata extraction with PII/secret scrubbing

USAGE
  scrubkit scan <folder> [options]

OPTIONS
  --format <fmt>        Output format: csv, json, jsonl, parquet.
                        Default: inferred from --out's extension, else csv.
  --out <file>          Write to a file instead of stdout. Required for parquet.
  --redact[=<level>]    Redact PII + secrets. Level: standard (default) or aggressive.
                        Omit the flag to extract without redacting.
  --preset <name>       Built-in redaction preset: secrets, pci, gdpr, or hipaa.
  --rules <file>        JSON file of custom redaction rules + allow/deny/disable lists
                        (implies --redact). See the format in the Scrubkit.Tool README.
  --fail-on-redaction   Exit with code 2 if any PII or secret is redacted (CI/CD gate;
                        implies --redact when no level is set).
  --summary-json <file> Write a machine-readable JSON audit summary of scan & redaction counts.
  --sarif <file>        Write a SARIF 2.1.0 report of redaction findings for Code Scanning / CI.
  --preserve-structure  Preserve Markdown headings, paragraphs, and tables across Office/ODF/EPUB/PDF/HTML/text.
  --no-recurse          Only the top folder (default: recurse all nested folders).
  --hash                Compute a SHA-256 content hash per file.
  --verify-hash         On --since scans, verify SHA-256 hash when only timestamp changed (implies --hash).
  --include <exts>      Comma-separated extension filter, e.g. --include .pdf,.docx
  --ext <exts>          Additional file extensions to read as plain text, e.g. --ext .cs,.py,.env
  --since <manifest>    Incremental scan: only output files changed since <manifest>
                        (a missing file = first run). Skips unchanged files.
  --manifest <file>     Write a manifest of this scan to <file> (for a later --since).
  --max-files <n>       Stop after n files (0 = no limit).
  --max-bytes <n>       Skip files larger than n bytes (0 = no limit).
  --max-text <n>        Clip extracted text to n characters (0 = no clip).
  --local-time          Emit local-time timestamps (with offset) instead of UTC.
  -h, --help            Show this help.
  -v, --version         Show the version.

EXAMPLES
  scrubkit scan ./docs
  scrubkit scan ./docs --redact --format jsonl --out docs.jsonl
  scrubkit scan ./docs --redact=aggressive --include .pdf,.eml --hash
  scrubkit scan ./data --format parquet --out data.parquet
  scrubkit scan ./docs --since state.txt --manifest state.txt --out delta.jsonl

Everything runs on your machine — no network calls. Best-effort scrubbing, not a
compliance tool.");
    }
}

public enum OutputFormat { Csv, Json, JsonLines, Parquet }

internal sealed class Options
{
    public string? Folder { get; private set; }
    public bool Recurse { get; private set; } = true;
    public RedactionLevel Redaction { get; private set; } = RedactionLevel.Off;
    public OutputFormat Format { get; private set; } = OutputFormat.Csv;
    public string? Out { get; private set; }
    public bool Hash { get; private set; }
    public bool VerifyHash { get; private set; }
    public bool Utc { get; private set; } = true;
    public string? Since { get; private set; }
    public string? Manifest { get; private set; }
    public string? Rules { get; private set; }
    public StandardRedactorOptions? Preset { get; private set; }
    public bool FailOnRedaction { get; private set; }
    public bool PreserveStructure { get; private set; }
    public string? SummaryJson { get; private set; }
    public string? Sarif { get; private set; }
    public List<string> Include { get; } = new();
    public List<string> ExtraExtensions { get; } = new();
    public int? MaxFiles { get; private set; }
    public long? MaxBytes { get; private set; }
    public int? MaxText { get; private set; }

    public static Options Parse(string[] args)
    {
        var opts = new Options();
        var formatExplicit = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            var (key, inlineValue) = SplitInline(arg);

            switch (key)
            {
                case "--format":
                    opts.Format = ParseFormat(Value(key, inlineValue, args, ref i));
                    formatExplicit = true;
                    break;
                case "--out":
                    opts.Out = Value(key, inlineValue, args, ref i);
                    break;
                case "--redact":
                    opts.Redaction = inlineValue is null
                        ? RedactionLevel.Standard
                        : ParseLevel(inlineValue);
                    break;
                case "--no-recurse":
                    opts.Recurse = false;
                    break;
                case "--recurse":
                    opts.Recurse = true;
                    break;
                case "--hash":
                    opts.Hash = true;
                    break;
                case "--verify-hash":
                    opts.VerifyHash = true;
                    opts.Hash = true;
                    break;
                case "--local-time":
                    opts.Utc = false;
                    break;
                case "--since":
                    opts.Since = Value(key, inlineValue, args, ref i);
                    break;
                case "--manifest":
                    opts.Manifest = Value(key, inlineValue, args, ref i);
                    break;
                case "--rules":
                    opts.Rules = Value(key, inlineValue, args, ref i);
                    break;
                case "--preset":
                    opts.Preset = ParsePreset(Value(key, inlineValue, args, ref i));
                    break;
                case "--fail-on-redaction":
                    opts.FailOnRedaction = true;
                    if (opts.Redaction == RedactionLevel.Off)
                        opts.Redaction = RedactionLevel.Standard;
                    break;
                case "--preserve-structure":
                    opts.PreserveStructure = true;
                    break;
                case "--summary-json":
                    opts.SummaryJson = Value(key, inlineValue, args, ref i);
                    break;
                case "--sarif":
                    opts.Sarif = Value(key, inlineValue, args, ref i);
                    break;
                case "--include":
                    foreach (var ext in Value(key, inlineValue, args, ref i).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        opts.Include.Add(ext);
                    break;
                case "--ext":
                    foreach (var ext in Value(key, inlineValue, args, ref i).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        opts.ExtraExtensions.Add(ext);
                    break;
                case "--max-files":
                    opts.MaxFiles = ParseInt(key, Value(key, inlineValue, args, ref i));
                    break;
                case "--max-bytes":
                    opts.MaxBytes = ParseLong(key, Value(key, inlineValue, args, ref i));
                    break;
                case "--max-text":
                    opts.MaxText = ParseInt(key, Value(key, inlineValue, args, ref i));
                    break;
                default:
                    if (key.StartsWith('-'))
                        throw new ArgumentException($"unknown option '{key}'.");
                    if (opts.Folder is not null)
                        throw new ArgumentException($"unexpected extra argument '{arg}'.");
                    opts.Folder = arg;
                    break;
            }
        }

        // Infer format from the output file's extension when not given explicitly.
        if (!formatExplicit && opts.Out is not null)
            opts.Format = InferFormat(opts.Out) ?? opts.Format;

        return opts;
    }

    private static (string Key, string? Inline) SplitInline(string arg)
    {
        var eq = arg.IndexOf('=');
        return eq < 0 ? (arg, null) : (arg[..eq], arg[(eq + 1)..]);
    }

    // Value for an option: the inline "=value", else the next token.
    private static string Value(string key, string? inline, string[] args, ref int i)
    {
        if (inline is not null) return inline;
        if (i + 1 >= args.Length) throw new ArgumentException($"option '{key}' needs a value.");
        return args[++i];
    }

    private static OutputFormat ParseFormat(string value) => value.ToLowerInvariant() switch
    {
        "csv" => OutputFormat.Csv,
        "json" => OutputFormat.Json,
        "jsonl" or "ndjson" => OutputFormat.JsonLines,
        "parquet" => OutputFormat.Parquet,
        _ => throw new ArgumentException($"unknown format '{value}'. Use csv, json, jsonl, or parquet."),
    };

    private static OutputFormat? InferFormat(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".csv" => OutputFormat.Csv,
        ".json" => OutputFormat.Json,
        ".jsonl" or ".ndjson" => OutputFormat.JsonLines,
        ".parquet" => OutputFormat.Parquet,
        _ => null,
    };

    private static RedactionLevel ParseLevel(string value) => value.ToLowerInvariant() switch
    {
        "standard" => RedactionLevel.Standard,
        "aggressive" => RedactionLevel.Aggressive,
        "off" => RedactionLevel.Off,
        _ => throw new ArgumentException($"unknown redaction level '{value}'. Use standard or aggressive."),
    };

    private static StandardRedactorOptions ParsePreset(string value) => value.ToLowerInvariant() switch
    {
        "secrets" or "secrets-only" => StandardRedactorOptions.ForSecretsOnly(),
        "pci" or "pci-dss" => StandardRedactorOptions.ForPciDss(),
        "gdpr" => StandardRedactorOptions.ForGdpr(),
        "hipaa" => StandardRedactorOptions.ForHipaa(),
        _ => throw new ArgumentException($"unknown preset '{value}'. Use secrets, pci, gdpr, or hipaa."),
    };

    private static int ParseInt(string key, string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0
            ? n
            : throw new ArgumentException($"option '{key}' needs a non-negative integer, got '{value}'.");

    private static long ParseLong(string key, string value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0
            ? n
            : throw new ArgumentException($"option '{key}' needs a non-negative integer, got '{value}'.");
}
