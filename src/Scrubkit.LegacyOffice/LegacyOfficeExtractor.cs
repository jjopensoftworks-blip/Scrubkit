// Copyright © 2026 jjopensoftworks-blip

namespace Scrubkit;

/// <summary>
/// Reads the pre-2007 <b>binary</b> Microsoft Office formats — Word (<c>.doc</c>),
/// Excel (<c>.xls</c>), and PowerPoint (<c>.ppt</c>). The body text becomes
/// <see cref="ExtractedContent.Text"/> and the Title / Author / Subject document properties
/// become metadata.
/// </summary>
public sealed class LegacyOfficeExtractor : IStreamFileExtractor
{
    /// <inheritdoc/>
    public bool CanHandle(string extension) => extension is ".doc" or ".xls" or ".ppt";

    /// <inheritdoc/>
    public ExtractedContent Extract(string path) =>
        ExtractBytes(File.ReadAllBytes(path), Path.GetExtension(path).ToLowerInvariant());

    /// <inheritdoc/>
    public ExtractedContent Extract(Stream stream, string extension, bool preserveStructure = false)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ExtractBytes(ms.ToArray(), extension.ToLowerInvariant());
    }

    private static ExtractedContent ExtractBytes(byte[] bytes, string ext)
    {
        var cf = new CompoundFile(bytes);
        var meta = SummaryInformation.Read(cf);
        var text = ext switch
        {
            ".doc" => DocText.Read(cf),
            ".xls" => XlsText.Read(cf),
            ".ppt" => PptText.Read(cf),
            _ => "",
        };
        return new ExtractedContent(meta, text);
    }
}
