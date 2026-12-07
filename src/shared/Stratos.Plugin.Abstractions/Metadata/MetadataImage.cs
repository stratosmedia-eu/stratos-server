// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Plugin.Abstractions.Metadata;

/// <summary>An image a metadata provider offers for an item. The server downloads, stores, and resizes it.</summary>
/// <param name="Type">The role of the image.</param>
/// <param name="Location">
/// Where the image is: an absolute <c>https</c> URL when <paramref name="IsRemote"/> is <c>true</c>;
/// otherwise a path relative to the item's library root, with <c>/</c> between segments.
/// </param>
/// <param name="IsRemote">
/// <c>true</c> (the default) for an image at an outside service, <c>false</c> for a file in the library
/// (a <c>poster.jpg</c> next to the movie).
/// </param>
public sealed record MetadataImage(ImageType Type, string Location, bool IsRemote = true)
{
    /// <summary>Gets the language of text in the image as an IETF BCP 47 tag, or <c>null</c> for an image without text.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the width in pixels, when the provider knows it.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the height in pixels, when the provider knows it.</summary>
    public int? Height { get; init; }
}
