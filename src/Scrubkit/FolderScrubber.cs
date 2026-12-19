// Copyright © 2026 jjopensoftworks-blip

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Scrubkit;

/// <summary>
/// The public entry point. Point it at a folder and get back a table of
/// <see cref="FileRecord"/> — text + metadata per file. Fully offline and non-throwing
/// per file (problems surface as <see cref="FileRecord.Warnings"/>). Redaction is opt-in:
/// supply an <see cref="IRedactor"/> via <see cref="ReadOptions.Redactor"/>.
///
/// The fast built-in extractors cover PDF, Office (docx/pptx/xlsx), plain text and
/// image metadata. Register your own <see cref="IFileExtractor"/> implementations via
/// <see cref="ReadOptions.Extractors"/>.
/// </summary>
public sealed class FolderScrubber
{
    private readonly ReadOptions _options;
    private readonly IRedactor? _redactor;
    private readonly List<IFileExtractor> _extractors;

    public FolderScrubber(ReadOptions? options = null)
    {
        _options = options ?? new ReadOptions();

        // Redaction is the caller's choice: an explicit Redactor wins; otherwise the
        // built-in is used only when a level was requested. With neither, _redactor stays
        // null and extracted text is returned exactly as read.
        _redactor = _options.Redactor
            ?? (_options.Redaction != RedactionLevel.Off ? new StandardRedactor(_options.Redaction) : null);

        // Registered add-ons first (can override), then the zero-dependency built-ins.
        _extractors = new List<IFileExtractor>(_options.Extractors)
        {
            new OfficeExtractor(_options.PreserveStructure),
            new HtmlExtractor(_options.PreserveStructure),
            new RtfExtractor(),
            new PlainTextExtractor(_options.ExtraTextExtensions),
        };

        // Normalize the exclusion set to full paths once, so a run never ingests its own output.
        _excluded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in _options.ExcludePaths)
        {
            try { _excluded.Add(Path.GetFullPath(p)); } catch { /* ignore an unparseable path */ }
        }
    }

    private readonly HashSet<string> _excluded;

    /// <summary>
    /// Scrub a single file at <paramref name="filePath"/> and return its <see cref="FileRecord"/>.
    /// Like folder scans, per-file extraction or I/O problems do not throw and are recorded in
    /// <see cref="FileRecord.Warnings"/>.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="filePath"/> is null or whitespace.</exception>
    public Task<FileRecord> ReadFileAsync(string filePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("File path is required.", nameof(filePath));

        return Task.Run(() => ReadOne(filePath), ct);
    }

    /// <summary>
    /// Scrub an in-memory <paramref name="content"/> stream (such as an uploaded web file, cloud
    /// blob stream, or memory buffer) using <paramref name="fileName"/> to determine the file
    /// extension, name, and bucket, returning its <see cref="FileRecord"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="fileName"/> is null or whitespace.</exception>
    public async Task<FileRecord> ReadFileAsync(Stream content, string fileName, CancellationToken ct = default)
    {
        if (content is null)
            throw new ArgumentNullException(nameof(content));
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("File name is required.", nameof(fileName));

        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var extractor = ExtractorFor(ext);

        // Zero-disk fast path whenever the matched extractor supports streams (or no extractor matches).
        if (extractor is null or IStreamFileExtractor)
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, 81920, ct).ConfigureAwait(false);
            return ReadStreamInMemory(buffer, fileName, ext, extractor as IStreamFileExtractor);
        }

        // Legacy fallback for custom third-party IFileExtractor implementations that require a disk path.
        var tempPath = Path.Combine(Path.GetTempPath(), $"scrubkit-{Guid.NewGuid():N}{ext}");
        try
        {
            using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await content.CopyToAsync(fs, 81920, ct).ConfigureAwait(false);
            }

            return await Task.Run(() => ReadOneCore(tempPath, fileName), ct).ConfigureAwait(false);
        }
        finally
        {
            try { File.Delete(tempPath); } catch { /* best-effort cleanup */ }
        }
    }

    private FileRecord ReadStreamInMemory(MemoryStream buffer, string logicalPath, string ext, IStreamFileExtractor? extractor)
    {
        var bucket = Buckets.For(ext);
        var name = Path.GetFileName(logicalPath);
        var folder = Path.GetFileName(Path.GetDirectoryName(logicalPath)) ?? "";
        long size = buffer.Length;
        DateTime modified = DateTime.UtcNow;
        var warnings = new List<string>();
        bool tooBig = _options.MaxBytesPerFile > 0 && size > _options.MaxBytesPerFile;

        string? contentHash = null;
        if (_options.ComputeContentHash && !tooBig)
        {
            buffer.Position = 0;
            contentHash = Sha256Hex(buffer);
        }

        var meta = new Dictionary<string, string>();
        var text = "";
        var redactions = new Dictionary<string, int>();

        if (extractor is null)
        {
            // Unknown type: metadata-only row, no content.
        }
        else if (tooBig)
        {
            warnings.Add($"skipped-content: {size} bytes over limit");
        }
        else
        {
            ExtractedContent extracted;
            try
            {
                buffer.Position = 0;
                extracted = extractor.Extract(buffer, ext, _options.PreserveStructure);
            }
            catch (Exception e)
            {
                extracted = ExtractedContent.Empty;
                warnings.Add($"extract-failed: {e.GetType().Name}");
            }

            (meta, text, redactions) = FinalizeContent(extracted, warnings);
        }

        Emit(logicalPath, bucket, text, warnings);

        return new FileRecord
        {
            Path = logicalPath,
            Name = name,
            Extension = ext,
            Folder = folder,
            SizeBytes = size,
            Modified = modified,
            TypeBucket = bucket,
            Metadata = meta,
            Text = text,
            Redactions = redactions,
            Warnings = warnings,
            ContentHash = contentHash,
        };
    }

    /// <summary>
    /// Scrub every eligible file under <paramref name="rootPath"/> and return the whole
    /// table. Buffers all records in memory — for large trees prefer
    /// <see cref="ReadStreamAsync"/>.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException">The root folder does not exist.</exception>
    public async Task<IReadOnlyList<FileRecord>> ReadAsync(string rootPath, CancellationToken ct = default)
    {
        var results = new List<FileRecord>();
        await foreach (var record in ReadStreamAsync(rootPath, ct).ConfigureAwait(false))
            results.Add(record);
        return results;
    }

    /// <summary>
    /// Scrub every eligible file under <paramref name="rootPath"/>, yielding each
    /// <see cref="FileRecord"/> as it is produced — so callers can process huge trees
    /// without buffering the whole table. Records are yielded in enumeration order even
    /// when <see cref="ReadOptions.MaxDegreeOfParallelism"/> &gt; 1.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException">The root folder does not exist.</exception>
    public async IAsyncEnumerable<FileRecord> ReadStreamAsync(
        string rootPath, [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (!Directory.Exists(rootPath))
            throw new DirectoryNotFoundException($"Folder not found: {rootPath}");

        int dop = Math.Max(1, _options.MaxDegreeOfParallelism);
        int max = _options.MaxFiles;
        int started = 0;

        // A sliding FIFO window of in-flight tasks: bounds concurrency to `dop` while
        // preserving order (we dequeue — and yield — in the order work was started).
        var window = new Queue<Task<FileRecord>>(dop);

        using var paths = Enumerate(rootPath).GetEnumerator();
        bool hasMore = paths.MoveNext();

        while (true)
        {
            while (hasMore && window.Count < dop && (max <= 0 || started < max))
            {
                ct.ThrowIfCancellationRequested();
                var path = paths.Current;
                window.Enqueue(Task.Run(() => ReadOne(path), ct));
                started++;
                hasMore = paths.MoveNext();
            }

            if (window.Count == 0)
                yield break;

            yield return await window.Dequeue().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Scrub only the files that changed since <paramref name="baseline"/>. A file is
    /// <em>unchanged</em> when its path is in the baseline with the same size and last-write
    /// time; unchanged files are skipped (never re-extracted) and carried into the result
    /// manifest as-is. Added / modified files are extracted and returned in
    /// <see cref="IncrementalResult.Changed"/>; paths gone from disk are in
    /// <see cref="IncrementalResult.Removed"/>. Persist <see cref="IncrementalResult.Manifest"/>
    /// and pass it back as the baseline next time.
    ///
    /// Change detection is size + mtime only (no re-read), so a file that was touched but not
    /// edited counts as modified. Pass <see cref="Manifest.Empty"/> to treat every file as new.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException">The root folder does not exist.</exception>
    public async Task<IncrementalResult> ReadChangesAsync(
        string rootPath, Manifest baseline, CancellationToken ct = default)
    {
        if (baseline is null) throw new ArgumentNullException(nameof(baseline));
        if (!Directory.Exists(rootPath))
            throw new DirectoryNotFoundException($"Folder not found: {rootPath}");

        int dop = Math.Max(1, _options.MaxDegreeOfParallelism);
        int max = _options.MaxFiles;
        int started = 0;

        var changed = new List<FileRecord>();
        var entries = new List<ManifestEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var window = new Queue<Task<DeltaOutcome>>(dop);

        using var paths = Enumerate(rootPath).GetEnumerator();
        bool hasMore = paths.MoveNext();

        while (true)
        {
            while (hasMore && window.Count < dop && (max <= 0 || started < max))
            {
                ct.ThrowIfCancellationRequested();
                var path = paths.Current;
                seen.Add(path);
                started++;
                hasMore = paths.MoveNext();

                long size = -1;
                DateTime modified = DateTime.MinValue;
                try { var info = new FileInfo(path); size = info.Length; modified = info.LastWriteTimeUtc; }
                catch { /* stat failed → treat as changed so it gets reprocessed */ }

                if (size >= 0 && baseline.TryGet(path, out var prev) && prev.SizeBytes == size)
                {
                    if (prev.Modified == modified)
                    {
                        _options.OnDiagnostic?.Invoke(new ScrubDiagnostic(path, "unchanged", "unchanged", isWarning: false));
                        window.Enqueue(Task.FromResult(new DeltaOutcome(null, prev)));
                        continue;
                    }

                    bool canVerifyHash = _options.VerifyHashOnTimestampChange
                        && prev.ContentHash is not null
                        && (_options.MaxBytesPerFile <= 0 || size <= _options.MaxBytesPerFile);
                    if (canVerifyHash)
                    {
                        var capturedPrev = prev;
                        var capturedMod = modified;
                        var capturedSize = size;
                        window.Enqueue(Task.Run(() => VerifyHashOrReadOne(path, capturedSize, capturedMod, capturedPrev), ct));
                        continue;
                    }
                }

                window.Enqueue(Task.Run(() =>
                {
                    var rec = ReadOne(path);
                    return new DeltaOutcome(rec, ManifestEntry.From(rec));
                }, ct));
            }

            if (window.Count == 0)
                break;

            var outcome = await window.Dequeue().ConfigureAwait(false);
            if (outcome.Record is not null)
                changed.Add(outcome.Record);
            entries.Add(outcome.Entry);
        }

        var removed = baseline.Entries
            .Select(e => e.Path)
            .Where(p => !seen.Contains(p))
            .ToList();

        return new IncrementalResult
        {
            Changed = changed,
            Removed = removed,
            Manifest = new Manifest(entries),
        };
    }

    private DeltaOutcome VerifyHashOrReadOne(string path, long size, DateTime modified, ManifestEntry prev)
    {
        try
        {
            var hash = Sha256Hex(path);
            if (string.Equals(hash, prev.ContentHash, StringComparison.Ordinal))
            {
                _options.OnDiagnostic?.Invoke(new ScrubDiagnostic(path, "unchanged", "unchanged (hash matched)", isWarning: false));
                return new DeltaOutcome(null, new ManifestEntry
                {
                    Path = prev.Path,
                    SizeBytes = size,
                    Modified = modified,
                    ContentHash = hash,
                });
            }
        }
        catch
        {
            // Fall through to ReadOne so any I/O failure is surfaced as a standard FileRecord warning.
        }

        var record = ReadOne(path);
        return new DeltaOutcome(record, ManifestEntry.From(record));
    }

    private readonly struct DeltaOutcome
    {
        public FileRecord? Record { get; }
        public ManifestEntry Entry { get; }
        public DeltaOutcome(FileRecord? record, ManifestEntry entry)
        {
            Record = record;
            Entry = entry;
        }
    }

    private IEnumerable<string> Enumerate(string root)
    {
        var opt = _options.Recursion == Recursion.AllNested
            ? SearchOption.AllDirectories
            : SearchOption.TopDirectoryOnly;
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(root, "*", opt); }
        catch { yield break; }

        foreach (var f in files)
        {
            var ext = Path.GetExtension(f);
            if (_options.IncludeExtensions.Count > 0 &&
                !_options.IncludeExtensions.Contains(ext.TrimStart('.')) &&
                !_options.IncludeExtensions.Contains(ext))
                continue;
            if (_excluded.Count > 0)
            {
                string full;
                try { full = Path.GetFullPath(f); } catch { full = f; }
                if (_excluded.Contains(full)) continue;
            }
            yield return f;
        }
    }

    private IFileExtractor? ExtractorFor(string ext) =>
        _extractors.FirstOrDefault(e => e.CanHandle(ext));

    private FileRecord ReadOne(string path) => ReadOneCore(path, null);

    private FileRecord ReadOneCore(string path, string? displayPath)
    {
        var logicalPath = displayPath ?? path;
        var ext = Path.GetExtension(logicalPath).ToLowerInvariant();
        var bucket = Buckets.For(ext);
        var name = Path.GetFileName(logicalPath);
        var folder = Path.GetFileName(Path.GetDirectoryName(logicalPath)) ?? "";
        long size = 0;
        DateTime modified = DateTime.MinValue;
        var warnings = new List<string>();

        try
        {
            var info = new FileInfo(path);
            size = info.Length;
            modified = info.LastWriteTimeUtc;
        }
        catch { warnings.Add("stat-failed"); }

        var meta = new Dictionary<string, string>();
        var text = "";
        var redactions = new Dictionary<string, int>();

        var extractor = ExtractorFor(ext);
        bool tooBig = _options.MaxBytesPerFile > 0 && size > _options.MaxBytesPerFile;

        string? contentHash = null;
        if (_options.ComputeContentHash && !tooBig)
        {
            try { contentHash = Sha256Hex(path); }
            catch { warnings.Add("hash-failed"); }
        }

        if (extractor is null)
        {
            // Unknown type: metadata-only row, no content.
        }
        else if (tooBig)
        {
            warnings.Add($"skipped-content: {size} bytes over limit");
        }
        else
        {
            ExtractedContent content;
            try
            {
                content = extractor is IStructuredFileExtractor structured
                    ? structured.Extract(path, _options.PreserveStructure)
                    : extractor.Extract(path);
            }
            catch (Exception e) { content = ExtractedContent.Empty; warnings.Add($"extract-failed: {e.GetType().Name}"); }

            (meta, text, redactions) = FinalizeContent(content, warnings);
        }

        Emit(logicalPath, bucket, text, warnings);

        return new FileRecord
        {
            Path = logicalPath,
            Name = name,
            Extension = ext,
            Folder = folder,
            SizeBytes = size,
            Modified = modified,
            TypeBucket = bucket,
            Metadata = meta,
            Text = text,
            Redactions = redactions,
            Warnings = warnings,
            ContentHash = contentHash,
        };
    }

    private (Dictionary<string, string> Meta, string Text, Dictionary<string, int> Redactions) FinalizeContent(
        ExtractedContent content, List<string> warnings)
    {
        var meta = CopyDict(content.Metadata);
        var redactions = new Dictionary<string, int>();
        var t = _options.PreserveStructure ? NormalizeLines(content.Text) : Normalize(content.Text);

        if (_options.MaxTextLength > 0 && t.Length > _options.MaxTextLength)
        {
            t = t[.._options.MaxTextLength];
            warnings.Add("text-clipped");
        }

        var text = t;

        // Redaction runs only when the caller opted in (see the constructor).
        if (_redactor is not null)
        {
            var red = _redactor.Redact(t);
            text = red.Text;
            redactions = CopyDict(red.Counts);

            // Metadata can carry the same values (authors, subjects) — redact it too.
            var keys = meta.Keys.ToArray();
            foreach (var key in keys)
            {
                var mr = _redactor.Redact(meta[key]);
                meta[key] = mr.Text;
                foreach (var kv in mr.Counts)
                    redactions[kv.Key] = redactions.GetValueOrDefault(kv.Key) + kv.Value;
            }
        }

        return (meta, text, redactions);
    }

    private static Dictionary<TKey, TValue> CopyDict<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> source)
        where TKey : notnull
    {
        var dict = new Dictionary<TKey, TValue>(source.Count);
        foreach (var kv in source) dict[kv.Key] = kv.Value;
        return dict;
    }

    // Fire the optional per-file diagnostics: one per warning, then a "read" event — but only
    // when the file was actually read (not skipped, extract-failed, or stat-failed).
    private void Emit(string path, string bucket, string text, List<string> warnings)
    {
        var onDiagnostic = _options.OnDiagnostic;
        if (onDiagnostic is null) return;

        var read = true;
        foreach (var w in warnings)
        {
            var colon = w.IndexOf(':');
            var evt = colon >= 0 ? w.Substring(0, colon) : w;
            onDiagnostic(new ScrubDiagnostic(path, evt, w, isWarning: true));
            if (evt is "skipped-content" or "extract-failed" or "stat-failed") read = false;
        }

        if (read)
            onDiagnostic(new ScrubDiagnostic(path, "read", $"{bucket}, {text.Length} chars", isWarning: false));
    }

    private static string Sha256Hex(string path)
    {
        using var stream = File.OpenRead(path);
        return Sha256Hex(stream);
    }

    private static string Sha256Hex(Stream stream)
    {
        byte[] bytes;
#if NET8_0_OR_GREATER
        bytes = System.Security.Cryptography.SHA256.HashData(stream);
#else
        using (var sha = System.Security.Cryptography.SHA256.Create())
            bytes = sha.ComputeHash(stream);
#endif
        return HexBytes(bytes);
    }

    private static string HexBytes(byte[] bytes)
    {
        const string hexChars = "0123456789abcdef";
        char[] chars = new char[bytes.Length * 2];
        for (int i = 0; i < bytes.Length; i++)
        {
            byte b = bytes[i];
            chars[i * 2] = hexChars[b >> 4];
            chars[i * 2 + 1] = hexChars[b & 0x0F];
        }
        return new string(chars);
    }

    public static string Normalize(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
            return "";

        ReadOnlySpan<char> span = s.AsSpan().Trim();
        if (span.IsEmpty)
            return "";

        bool needsNormalization = false;
        int targetLen = 0;
        bool inWhitespace = false;

        for (int i = 0; i < span.Length; i++)
        {
            char c = span[i];
            if (char.IsWhiteSpace(c))
            {
                if (!inWhitespace)
                {
                    inWhitespace = true;
                    targetLen++;
                    if (c != ' ')
                        needsNormalization = true;
                }
                else
                {
                    needsNormalization = true;
                }
            }
            else
            {
                inWhitespace = false;
                targetLen++;
            }
        }

        if (!needsNormalization && span.Length == s.Length)
            return s;

        if (!needsNormalization)
            return span.ToString();

#if NET8_0_OR_GREATER
        return string.Create(targetLen, s, (dest, src) =>
        {
            ReadOnlySpan<char> srcSpan = src.AsSpan().Trim();
            int writeIdx = 0;
            bool insideWs = false;
            for (int i = 0; i < srcSpan.Length; i++)
            {
                char c = srcSpan[i];
                if (char.IsWhiteSpace(c))
                {
                    if (!insideWs)
                    {
                        insideWs = true;
                        dest[writeIdx++] = ' ';
                    }
                }
                else
                {
                    insideWs = false;
                    dest[writeIdx++] = c;
                }
            }
        });
#else
        var sb = new System.Text.StringBuilder(targetLen);
        bool insideWs = false;
        for (int i = 0; i < span.Length; i++)
        {
            char c = span[i];
            if (char.IsWhiteSpace(c))
            {
                if (!insideWs)
                {
                    insideWs = true;
                    sb.Append(' ');
                }
            }
            else
            {
                insideWs = false;
                sb.Append(c);
            }
        }
        return sb.ToString();
#endif
    }

    /// <summary>
    /// Normalizes horizontal whitespace within lines while preserving single line breaks and
    /// collapsing multiple blank lines into clean <c>\n\n</c> paragraph breaks.
    /// </summary>
    public static string NormalizeLines(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
            return "";

        var sb = new System.Text.StringBuilder(s.Length);
        var lineSb = new System.Text.StringBuilder();
        int consecutiveNewlines = 0;

        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\r')
            {
                if (i + 1 < s.Length && s[i + 1] == '\n') i++;
                c = '\n';
            }

            if (c == '\n')
            {
                FlushLine(sb, lineSb, ref consecutiveNewlines);
            }
            else if (char.IsWhiteSpace(c))
            {
                if (lineSb.Length > 0 && lineSb[lineSb.Length - 1] != ' ')
                    lineSb.Append(' ');
            }
            else
            {
                lineSb.Append(c);
            }
        }

        FlushLine(sb, lineSb, ref consecutiveNewlines);
        while (sb.Length > 0 && sb[sb.Length - 1] == '\n')
            sb.Length--;

        return sb.ToString();
    }

    private static void FlushLine(System.Text.StringBuilder sb, System.Text.StringBuilder lineSb, ref int consecutiveNewlines)
    {
        if (lineSb.Length > 0 && lineSb[lineSb.Length - 1] == ' ')
            lineSb.Length--;

        if (lineSb.Length == 0)
        {
            if (sb.Length > 0 && consecutiveNewlines < 2)
            {
                sb.Append('\n');
                consecutiveNewlines++;
            }
        }
        else
        {
            sb.Append(lineSb);
            sb.Append('\n');
            lineSb.Clear();
            consecutiveNewlines = 1;
        }
    }
}
