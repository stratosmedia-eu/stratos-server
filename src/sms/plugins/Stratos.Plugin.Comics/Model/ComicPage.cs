// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Comics.Model;

/// <summary>One page of a comic in reading order.</summary>
/// <param name="EntryName">The image's entry in the archive (what CMX-02 reads; never a path on disk).</param>
/// <param name="SizeBytes">The image's size once inflated, as the archive gives it.</param>
public sealed record ComicPage(string EntryName, long SizeBytes)
{
    /// <summary>Gets what the page is.</summary>
    public PageType Type { get; init; } = PageType.Story;

    /// <summary>Gets whether the image is a two-page spread.</summary>
    public bool IsDoublePage { get; init; }

    /// <summary>Gets the image's width in pixels when ComicInfo gives it, or <c>null</c>.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the image's height in pixels when ComicInfo gives it, or <c>null</c>.</summary>
    public int? Height { get; init; }
}
