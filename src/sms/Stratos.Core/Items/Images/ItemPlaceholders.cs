// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using Stratos.Sdk;

namespace Stratos.Core.Items.Images;

/// <summary>
/// Which brand picture stands in for an item that has no card picture (BRD-11.2): the kind decides the picture and its shape
/// (portrait, square or 16:9). An item gets the placeholder when it has neither a primary image nor a thumb; a backdrop or a
/// logo alone does not count. A match or an upload that adds a real image replaces it with no extra step, because the real
/// image's tag differs from the placeholder's.
/// </summary>
/// <remarks>
/// A placeholder tag names the picture and the brand version (<c>ph3-movie</c>), never the item, so the same tag and the same
/// picture answer for every item of a kind. Serving it without a sign-in therefore shows nothing about which items exist.
/// </remarks>
public static class ItemPlaceholders
{
    /// <summary>The prefix of every placeholder tag; the number is the brand version of the pictures.</summary>
    public const string TagPrefix = "ph3-";

    private static readonly Dictionary<ItemKind, string> Names = new()
    {
        [ItemKind.Movie] = "movie",
        [ItemKind.Series] = "show",
        [ItemKind.Season] = "season",
        [ItemKind.Episode] = "episode",
        [ItemKind.Album] = "album",
        [ItemKind.Track] = "track",
        [ItemKind.Audiobook] = "audiobook",
        [ItemKind.Podcast] = "podcast",
        [ItemKind.PodcastEpisode] = "podcast",
        [ItemKind.Book] = "ebook",
        [ItemKind.ComicSeries] = "comic",
        [ItemKind.ComicIssue] = "comic",
        [ItemKind.HomeVideo] = "video",
        [ItemKind.HomeVideoFolder] = "video",
    };

    // Size and BlurHash of each picture, so that item lists can describe a placeholder without decoding it. A test in
    // Stratos.MediaServer.Tests checks every row against the picture the server carries.
    private static readonly Dictionary<string, ImageAnalysis> Pictures = new(StringComparer.Ordinal)
    {
        ["movie"] = new(1000, 1500, "T51gB0f*VUk[fkZ|aHf6kZVUe:k["),
        ["show"] = new(1000, 1500, "T31WgBf+VUk]fkZ|aHf6kFZxe:ku"),
        ["season"] = new(1000, 1500, "T41g7]fiVBpMfiZ|aHf6kFVUf8k["),
        ["episode"] = new(1280, 720, "L31Wd2fkVUe:kufkZ}f6aHf6kZfk"),
        ["album"] = new(1000, 1000, "U81p#[f*VUaLkufkZ}e:aHf6kZf*Zye:k[kV"),
        ["track"] = new(1000, 1000, "U71gHIf5VUj_ktf5Z}kDZ|f6kZf+Zyflk@f4"),
        ["audiobook"] = new(1000, 1000, "U61gHHf*VBaLk[fkZ}e:Z|f6kZf*Zxe:k[kV"),
        ["podcast"] = new(1000, 1000, "U71gB3fkZxafktfkZ}e:aaf7kFfkZ{f6kuf*"),
        ["ebook"] = new(1000, 1500, "T41WgBf*ZykufkZ}aHf6kFZxe:ku"),
        ["comic"] = new(1000, 1500, "T41g7[f*VBk[fkZ|aHf7kZVBe:k["),
        ["video"] = new(1280, 720, "L41WjIfkVUaektfkZ}e:aHf6kZf*"),
        ["artist"] = new(1000, 1000, "U31WjIfkVBf5k[fkZ|f5Z|fkksf5VUfPk[fl"),
        ["person"] = new(1000, 1500, "T41WjJf*VUkufkZ}Z|f6kZVUf6k["),
    };

    /// <summary>Every placeholder picture name (<c>movie</c>, <c>show</c>, …), each once.</summary>
    public static IReadOnlyCollection<string> AllNames => Pictures.Keys;

    /// <summary>The placeholder picture of a kind, or <c>null</c> when the kind has none (photos, collections, unknown kinds).</summary>
    /// <param name="kind">The item's kind.</param>
    /// <returns>The picture name, for example <c>movie</c>.</returns>
    public static string? NameOf(ItemKind kind) => Names.GetValueOrDefault(kind);

    /// <summary>The role a kind's placeholder takes: <see cref="ImageType.Thumb"/> for the 16:9 pictures, else <see cref="ImageType.Primary"/>.</summary>
    /// <param name="name">The picture name.</param>
    /// <returns>The role.</returns>
    public static ImageType RoleOf(string name) => Describe(name) is { } picture && picture.Width > picture.Height ? ImageType.Thumb : ImageType.Primary;

    /// <summary>The size and BlurHash of a placeholder picture.</summary>
    /// <param name="name">The picture name.</param>
    /// <returns>The description, or <c>null</c> for an unknown name.</returns>
    public static ImageAnalysis? Describe(string name) => Pictures.GetValueOrDefault(name);

    /// <summary>The tag of a placeholder picture.</summary>
    /// <param name="name">The picture name.</param>
    /// <returns>The tag, for example <c>ph3-movie</c>.</returns>
    public static string TagOf(string name) => TagPrefix + name;

    /// <summary>Reads a placeholder tag back to its picture name.</summary>
    /// <param name="tag">A tag from a request.</param>
    /// <param name="name">The picture name, when the tag is a placeholder tag.</param>
    /// <returns><c>true</c> when <paramref name="tag"/> names a known placeholder picture.</returns>
    public static bool TryParseTag(string? tag, [NotNullWhen(true)] out string? name)
    {
        name = null;
        if (tag is null || !tag.StartsWith(TagPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var candidate = tag[TagPrefix.Length..];
        if (!Pictures.ContainsKey(candidate))
        {
            return false;
        }

        name = candidate;
        return true;
    }

    /// <summary>Whether an item with these image roles needs the placeholder: it has no primary image and no thumb.</summary>
    /// <param name="kind">The item's kind.</param>
    /// <param name="roles">The roles of the item's images.</param>
    /// <param name="name">The placeholder picture, when it is needed.</param>
    /// <returns><c>true</c> when the placeholder stands in.</returns>
    public static bool IsNeeded(ItemKind kind, IEnumerable<ImageType> roles, [NotNullWhen(true)] out string? name)
    {
        ArgumentNullException.ThrowIfNull(roles);
        name = NameOf(kind);
        if (name is null || roles.Any(role => role is ImageType.Primary or ImageType.Thumb))
        {
            name = null;
            return false;
        }

        return true;
    }
}
