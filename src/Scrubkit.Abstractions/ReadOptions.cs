// Copyright © 2026 jjopensoftworks-blip

namespace Scrubkit;

/// <summary>How deep to walk from the root path.</summary>
public enum Recursion
{
    /// <summary>Only files directly in the given folder.</summary>
    TopOnly,
    /// <summary>The folder and every nested subfolder, to any depth.</summary>
    AllNested,
}

/// <summary>How aggressively to strip sensitive-looking values from extracted text.</summary>
public enum RedactionLevel
{
    /// <summary>Return raw text untouched.</summary>
    Off,
    /// <summary>Strip high-confidence patterns (emails, phones, card/SSN-like, IPs).</summary>
    Standard,
    /// <summary>Standard plus lower-confidence patterns (long digit runs, DOB-like dates).</summary>
    Aggressive,
}

/// <summary>
/// Knobs for a single extraction run. Sensible defaults: recurse everything, cap the
/// batch, and clip large files. Extracted text is returned exactly as read — redaction
/// is entirely the caller's choice: supply a <see cref="Redactor"/> (or set a
/// <see cref="Redaction"/> level) to opt in.
/// </summary>
public sealed class ReadOptions
{
    /// <summary>Walk the whole tree, or just the top folder. Default: <see cref="Recursion.AllNested"/>.</summary>
    public Recursion Recursion { get; set; } = Recursion.AllNested;

    /// <summary>Stop after this many files (0 = no limit). Default: 1000.</summary>
    public int MaxFiles { get; set; } = 1000;

    /// <summary>
    /// Skip files larger than this before opening them — checked against the file's size via
    /// a cheap stat, so oversized files are never read (they get a <c>skipped-content</c>
    /// warning). Default: 10 MB, which comfortably covers everyday documents while keeping the
    /// run fast. <c>0</c> = no limit — use with care: a multi-GB file will then be read in
    /// full (and, with <see cref="ComputeContentHash"/>, hashed in full).
    /// </summary>
    public long MaxBytesPerFile { get; set; } = 10 * 1024 * 1024;

    /// <summary>Clip extracted text to this many characters (0 = no clip). Default: 20 000.</summary>
    public int MaxTextLength { get; set; } = 20_000;

    /// <summary>
    /// How many files to process concurrently. Default: 1 (sequential). Raising it bounds
    /// parallel extraction to this many files at once while preserving result order. When
    /// &gt; 1, your <see cref="Extractors"/> and <see cref="Redactor"/> must be thread-safe
    /// (the built-ins are). Values &lt; 1 are treated as 1.
    /// </summary>
    public int MaxDegreeOfParallelism { get; set; } = 1;

    /// <summary>
    /// If non-empty, only these extensions are opened (e.g. <c>".pdf"</c>). Case-insensitive,
    /// leading dot optional. Empty = every extension a registered extractor can handle.
    /// </summary>
    public ISet<string> IncludeExtensions { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Additional file extensions to read as plain UTF-8 text (e.g. <c>".cs"</c>, <c>".py"</c>,
    /// <c>".ts"</c>, <c>".env"</c>, <c>".sql"</c>). Case-insensitive, leading dot optional.
    /// Empty by default.
    /// </summary>
    public ISet<string> ExtraTextExtensions { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Files to skip entirely, matched by full path (case-insensitive on Windows via
    /// normalization). Useful to keep a run from ingesting its own output — e.g. a CSV/JSON
    /// table or a manifest written into the scanned folder. Empty by default.
    /// </summary>
    public ISet<string> ExcludePaths { get; } =
        new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Extra format extractors (your own or from an add-on package). Tried BEFORE the
    /// built-ins, so an add-on can also override a built-in extractor.
    /// </summary>
    public IList<IFileExtractor> Extractors { get; } = new List<IFileExtractor>();

    /// <summary>
    /// Adds a format extractor instance to <see cref="Extractors"/> for this run.
    /// </summary>
    /// <param name="extractor">The extractor instance to register.</param>
    /// <returns>This <see cref="ReadOptions"/> instance for fluent chaining.</returns>
    public ReadOptions AddExtractor(IFileExtractor extractor)
    {
        if (extractor == null) throw new ArgumentNullException(nameof(extractor));
        if (!Extractors.Contains(extractor))
        {
            Extractors.Add(extractor);
        }
        return this;
    }

    /// <summary>
    /// Instantiates and registers a format extractor of type <typeparamref name="T"/> to <see cref="Extractors"/>.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IFileExtractor"/> type to instantiate.</typeparam>
    /// <returns>This <see cref="ReadOptions"/> instance for fluent chaining.</returns>
    public ReadOptions AddExtractor<T>() where T : IFileExtractor, new()
    {
        return AddExtractor(new T());
    }

    /// <summary>
    /// Convenience level for the built-in redactor, applied only when <see cref="Redactor"/>
    /// is null and this is not <see cref="RedactionLevel.Off"/>. Default: <c>Off</c> — the
    /// core extracts and does not redact unless you ask it to.
    /// </summary>
    public RedactionLevel Redaction { get; set; } = RedactionLevel.Off;

    /// <summary>
    /// The redactor applied to extracted text and metadata — this is how you opt into
    /// redaction. When set, it is used as-is (and takes precedence over
    /// <see cref="Redaction"/>). When null and <see cref="Redaction"/> is <c>Off</c>,
    /// nothing is redacted. Plug in <c>StandardRedactor</c> or your own <see cref="IRedactor"/>.
    /// </summary>
    public IRedactor? Redactor { get; set; }

    /// <summary>
    /// When true, compute a SHA-256 hash of each file's bytes and expose it on
    /// <see cref="FileRecord.ContentHash"/> — a stable dedup key for indexes. Off by default.
    /// It reads the whole file, so it is <b>bounded by <see cref="MaxBytesPerFile"/></b>:
    /// files over that limit are skipped (not hashed), which keeps very large files from
    /// hanging the run. Don't enable this together with <see cref="MaxBytesPerFile"/> = 0 on
    /// multi-GB files.
    /// </summary>
    public bool ComputeContentHash { get; set; }

    /// <summary>
    /// When <c>true</c>, incremental scans (<c>ReadChangesAsync</c>) verify a file's SHA-256
    /// content hash whenever its size matches the baseline <see cref="ManifestEntry"/> (with a
    /// recorded <see cref="ManifestEntry.ContentHash"/>) and only its last-write timestamp
    /// changed (e.g. after a <c>git checkout</c> or file touch). If the SHA-256 hash still
    /// matches, extraction is skipped and the entry is carried forward with the updated
    /// timestamp. Bounded by <see cref="MaxBytesPerFile"/>. Default: <c>false</c>.
    /// </summary>
    public bool VerifyHashOnTimestampChange { get; set; }

    /// <summary>
    /// When <c>true</c>, preserves document structure — paragraph breaks (<c>\n\n</c>), line breaks,
    /// Markdown headings (<c>#</c>–<c>######</c>), and Markdown tables (<c>| col | col |</c>) —
    /// instead of flattening all whitespace into a single line. Pairs directly with
    /// <c>ChunkMode.MarkdownSections</c> and <c>ChunkMode.Paragraphs</c> for structure-aware RAG
    /// ingestion. Default: <c>false</c>.
    /// </summary>
    public bool PreserveStructure { get; set; }

    /// <summary>
    /// Optional per-file diagnostics sink, invoked as each file is processed — successful
    /// reads and problems alike (see <see cref="ScrubDiagnostic.IsWarning"/>). Dependency-free:
    /// bridge it to <c>ILogger</c> via the <c>Scrubkit.Extensions.DependencyInjection</c>
    /// package, or handle it yourself. Must be thread-safe when
    /// <see cref="MaxDegreeOfParallelism"/> &gt; 1.
    /// </summary>
    public Action<ScrubDiagnostic>? OnDiagnostic { get; set; }
}
