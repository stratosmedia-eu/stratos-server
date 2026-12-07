// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using Stratos.Sdk;

namespace Stratos.Core.Items.Images;

/// <summary>
/// One image of an item: what and where it is, and what a client needs before it has loaded it (BlurHash, size).
/// The pixels are not stored; the original stays where it is and resized copies live in the cache directory.
/// </summary>
/// <param name="ItemId">The item the image belongs to.</param>
/// <param name="Type">The role of the image.</param>
/// <param name="Position">Zero-based place among the images of the same role (an item can have several backdrops).</param>
/// <param name="Source">Where the original lies.</param>
/// <param name="RootId">For a <see cref="ImageSource.Local"/> or <see cref="ImageSource.Embedded"/> image: the library root. Otherwise <c>null</c>.</param>
/// <param name="Location">A path relative to <paramref name="RootId"/> (for an embedded image, the media file that holds it), or an absolute https URL.</param>
/// <param name="Tag">Changes whenever the image changes; clients put it in the image URL so they can cache for good.</param>
/// <param name="BlurHash">The BlurHash of the image.</param>
/// <param name="Width">The width of the original, in pixels.</param>
/// <param name="Height">The height of the original, in pixels.</param>
/// <param name="ModifiedAt">When the original was last changed (the file's time; for a download, the time it was fetched).</param>
public sealed record ItemImage(
    Guid ItemId,
    ImageType Type,
    int Position,
    ImageSource Source,
    Guid? RootId,
    string Location,
    string Tag,
    string BlurHash,
    int Width,
    int Height,
    DateTimeOffset ModifiedAt)
{
    /// <summary>Gets the most images of one role an item keeps.</summary>
    public const int MaxPerType = 5;

    /// <summary>Gets the width divided by the height of the original.</summary>
    public double AspectRatio => Height == 0 ? 0 : (double)Width / Height;

    /// <summary>Builds the tag of an image: a hash of what identifies this version of the original.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="type">The role.</param>
    /// <param name="position">The position among the images of that role.</param>
    /// <param name="location">The path or URL of the original.</param>
    /// <param name="sizeBytes">The size of the original, in bytes.</param>
    /// <param name="modifiedAt">The time of the original's last change.</param>
    /// <returns>32 lowercase hex digits. The tag is not a secret, but nobody can guess it without knowing the file.</returns>
    public static string CreateTag(Guid itemId, ImageType type, int position, string location, long sizeBytes, DateTimeOffset modifiedAt)
    {
        var text = FormattableString.Invariant($"{itemId:N}|{type}|{position}|{location}|{sizeBytes}|{modifiedAt.UtcTicks}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16));
    }
}
