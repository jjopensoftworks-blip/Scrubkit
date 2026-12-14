// Copyright © 2026 jjopensoftworks-blip

namespace Scrubkit;

/// <summary>Text + embedded metadata pulled from one file.</summary>
public readonly struct ExtractedContent
{
    public IReadOnlyDictionary<string, string> Metadata { get; }
    public string Text { get; }

    public ExtractedContent(IReadOnlyDictionary<string, string> metadata, string text)
    {
        Metadata = metadata;
        Text = text;
    }

    public static ExtractedContent Empty { get; } =
        new(new Dictionary<string, string>(), "");
}

/// <summary>
/// The extension point. The core ships fast extractors for the common formats;
/// implement this for more types and register it via
/// <see cref="ReadOptions.Extractors"/>. Registered extractors are tried before the
/// built-ins, so an add-on can also override a built-in.
///
/// <see cref="Extract"/> may throw — <c>FolderScrubber</c> isolates failures
/// per file and surfaces them as warnings, never crashing the batch.
/// </summary>
public interface IFileExtractor
{
    /// <summary>True if this extractor handles the given lower-case extension (with dot).</summary>
    bool CanHandle(string extension);

    /// <summary>Open the file and return its text + metadata. Best-effort.</summary>
    ExtractedContent Extract(string path);
}

/// <summary>
/// Optional extension of <see cref="IFileExtractor"/> for extractors that can emit Markdown
/// headings, paragraphs, lists, and tables when <see cref="ReadOptions.PreserveStructure"/>
/// is <c>true</c>.
/// </summary>
public interface IStructuredFileExtractor : IFileExtractor
{
    /// <summary>
    /// Open the file and return its text + metadata, preserving Markdown structure when
    /// <paramref name="preserveStructure"/> is <c>true</c>.
    /// </summary>
    ExtractedContent Extract(string path, bool preserveStructure);
}

/// <summary>
/// Optional extension of <see cref="IFileExtractor"/> for extractors that can parse directly
/// from an in-memory <see cref="Stream"/> with zero temporary disk I/O.
/// </summary>
public interface IStreamFileExtractor : IFileExtractor
{
    /// <summary>
    /// Extract text + metadata directly from <paramref name="stream"/> for the given lower-case
    /// <paramref name="extension"/> (with leading dot), optionally preserving Markdown structure.
    /// </summary>
    ExtractedContent Extract(Stream stream, string extension, bool preserveStructure = false);
}
