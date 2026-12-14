// Copyright © 2026 jjopensoftworks-blip

using System.Collections.Generic;
using System.IO;

namespace Scrubkit;

/// <summary>Camera/software metadata from images (EXIF only — no pixels, no OCR).</summary>
public sealed class ImageExtractor : IStreamFileExtractor
{
    public bool CanHandle(string extension) => Buckets.IsImage(extension);

    public ExtractedContent Extract(string path) =>
        ExtractDirectories(MetadataExtractor.ImageMetadataReader.ReadMetadata(path));

    public ExtractedContent Extract(Stream stream, string extension, bool preserveStructure = false) =>
        ExtractDirectories(MetadataExtractor.ImageMetadataReader.ReadMetadata(stream));

    private static ExtractedContent ExtractDirectories(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        var meta = new Dictionary<string, string>();
        foreach (var d in directories)
            foreach (var tag in d.Tags)
                if (tag.Name is "Make" or "Model" or "Software" && !string.IsNullOrWhiteSpace(tag.Description))
                    meta[tag.Name] = tag.Description!.Trim();
        return new ExtractedContent(meta, "");
    }
}
