// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Sdk;

namespace Stratos.Plugin.Video.Metadata.Local;

/// <summary>Finds the artwork that lies next to an item: <c>poster.jpg</c>, <c>fanart.jpg</c>, <c>&lt;name&gt;-poster.jpg</c>, and the like.</summary>
internal static class LocalArtwork
{
    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".webp"];

    // The base names, in Kodi's and Jellyfin's spelling, per kind of image.
    private static readonly (string Name, ImageType Type)[] Names =
    [
        ("poster", ImageType.Primary), ("folder", ImageType.Primary), ("cover", ImageType.Primary),
        ("fanart", ImageType.Backdrop), ("backdrop", ImageType.Backdrop), ("background", ImageType.Backdrop),
        ("clearlogo", ImageType.Logo), ("logo", ImageType.Logo),
        ("landscape", ImageType.Thumb), ("thumb", ImageType.Thumb),
    ];

    /// <summary>Picks the image files out of a folder listing.</summary>
    /// <param name="entries">The entries of the folder.</param>
    /// <param name="fileBaseName">
    /// The name of the item's file without extension, for the <c>&lt;name&gt;-poster</c> forms, or <c>null</c>.
    /// </param>
    /// <param name="includeFolderNames">
    /// Whether <c>poster.jpg</c> and the like belong to the item: true for a movie in its own folder, a series,
    /// and a season; false for an episode, which shares its folder with others.
    /// </param>
    /// <returns>The images, the item's own forms first, as local entries (paths relative to the root).</returns>
    public static IReadOnlyList<MetadataImage> Find(IReadOnlyList<StorageEntry> entries, string? fileBaseName, bool includeFolderNames)
    {
        var files = entries.Where(entry => !entry.IsDirectory).ToArray();
        var images = new List<MetadataImage>();

        if (fileBaseName is { Length: > 0 })
        {
            foreach (var (name, type) in Names)
            {
                Add(images, files, $"{fileBaseName}-{name}", type);
            }
        }

        if (includeFolderNames)
        {
            foreach (var (name, type) in Names)
            {
                Add(images, files, name, type);
            }
        }

        return images;
    }

    /// <summary>Picks the image files for a season out of the season folder and series folder listings.</summary>
    /// <param name="seasonEntries">The entries of the season folder.</param>
    /// <param name="seriesEntries">The entries of the series folder, or <c>null</c>.</param>
    /// <param name="seasonNumber">The season number, or <c>null</c> if unknown.</param>
    /// <returns>The images, season-specific forms first, as local entries (paths relative to the root).</returns>
    public static IReadOnlyList<MetadataImage> FindSeason(
        IReadOnlyList<StorageEntry> seasonEntries,
        IReadOnlyList<StorageEntry>? seriesEntries,
        int? seasonNumber)
    {
        ArgumentNullException.ThrowIfNull(seasonEntries);

        var seasonFiles = seasonEntries.Where(entry => !entry.IsDirectory).ToArray();
        var seriesFiles = seriesEntries?.Where(entry => !entry.IsDirectory).ToArray() ?? [];
        var images = new List<MetadataImage>();

        if (seriesFiles.Length > 0)
        {
            if (seasonNumber == 0)
            {
                Add(images, seriesFiles, "season-specials-poster", ImageType.Primary);
                Add(images, seriesFiles, "season00-poster", ImageType.Primary);
                Add(images, seriesFiles, "season0-poster", ImageType.Primary);
                Add(images, seriesFiles, "season-specials-fanart", ImageType.Backdrop);
                Add(images, seriesFiles, "season00-fanart", ImageType.Backdrop);
                Add(images, seriesFiles, "season0-fanart", ImageType.Backdrop);
            }
            else if (seasonNumber is > 0)
            {
                Add(images, seriesFiles, $"season{seasonNumber.Value:D2}-poster", ImageType.Primary);
                Add(images, seriesFiles, $"season{seasonNumber.Value}-poster", ImageType.Primary);
                Add(images, seriesFiles, $"season{seasonNumber.Value:D2}-fanart", ImageType.Backdrop);
                Add(images, seriesFiles, $"season{seasonNumber.Value}-fanart", ImageType.Backdrop);
            }
        }

        foreach (var (name, type) in Names)
        {
            Add(images, seasonFiles, name, type);
        }

        if (seriesFiles.Length > 0)
        {
            Add(images, seriesFiles, "season-all-poster", ImageType.Primary);
        }

        return images;
    }

    private static void Add(List<MetadataImage> images, StorageEntry[] files, string baseName, ImageType type)
    {
        foreach (var extension in Extensions)
        {
            var wanted = baseName + extension;
            var match = files.FirstOrDefault(file => string.Equals(file.Name, wanted, StringComparison.OrdinalIgnoreCase));
            if (match is not null && !images.Any(image => image.Location == match.Path))
            {
                images.Add(new MetadataImage(type, match.Path, IsRemote: false));
            }
        }
    }
}
