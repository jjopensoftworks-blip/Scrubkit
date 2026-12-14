// Copyright © 2026 jjopensoftworks-blip

using System.Text;

namespace Scrubkit;

/// <summary>
/// Reads plain-text and structured configuration files directly
/// (<c>.txt</c>/<c>.md</c>/<c>.csv</c>/<c>.tsv</c>/<c>.log</c>/<c>.json</c>/<c>.xml</c>/<c>.yaml</c>/<c>.yml</c>/<c>.toml</c>/<c>.ini</c>),
/// plus any caller-supplied <see cref="ReadOptions.ExtraTextExtensions"/>.
/// </summary>
public sealed class PlainTextExtractor : IStreamFileExtractor
{
    // HTML/RTF are handled by dedicated cleaning extractors, not read raw here.
    private static readonly string[] DefaultExts =
    {
        ".txt", ".md", ".csv", ".tsv", ".log", ".json", ".xml", ".yaml", ".yml", ".toml", ".ini",
    };

    private readonly HashSet<string> _exts;

    public PlainTextExtractor() : this(null) { }

    public PlainTextExtractor(IEnumerable<string>? extraExtensions)
    {
        _exts = new HashSet<string>(DefaultExts, StringComparer.OrdinalIgnoreCase);
        if (extraExtensions is not null)
        {
            foreach (var raw in extraExtensions)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var trimmed = raw.Trim();
                _exts.Add(trimmed.StartsWith(".", StringComparison.Ordinal) ? trimmed : "." + trimmed);
            }
        }
    }

    public bool CanHandle(string extension) => _exts.Contains(extension);

    public ExtractedContent Extract(string path) =>
        new(new Dictionary<string, string>(), File.ReadAllText(path));

    public ExtractedContent Extract(Stream stream, string extension, bool preserveStructure = false)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);
        return new ExtractedContent(new Dictionary<string, string>(), reader.ReadToEnd());
    }
}
