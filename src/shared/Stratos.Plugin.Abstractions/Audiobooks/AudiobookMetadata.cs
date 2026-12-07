// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;

namespace Stratos.Plugin.Abstractions.Audiobooks;

/// <summary>
/// What is known about one audiobook beyond what every item has: who wrote and who reads it, the book series it is
/// part of, and its chapters. Passed through <see cref="IAudiobookMetadataEnricher"/>.
/// </summary>
/// <remarks>
/// Every value is optional, so an enricher that knows one thing returns a copy with that one thing set
/// (<c>metadata with { Narrators = [...] }</c>). A <c>null</c> list is read as empty.
/// </remarks>
public sealed record AudiobookMetadata
{
    /// <summary>Gets metadata that knows nothing yet.</summary>
    public static AudiobookMetadata Empty { get; } = new();

    /// <summary>Gets what every item has: title, description, year, genres, images, external IDs.</summary>
    public ItemMetadata Item { get; init => field = value ?? ItemMetadata.Empty; } = ItemMetadata.Empty;

    /// <summary>Gets the subtitle (<c>A Novel</c>), or <c>null</c>.</summary>
    public string? Subtitle { get; init; }

    /// <summary>Gets the authors in credit order.</summary>
    public IReadOnlyList<string> Authors { get; init => field = value ?? []; } = [];

    /// <summary>Gets the narrators in credit order.</summary>
    public IReadOnlyList<string> Narrators { get; init => field = value ?? []; } = [];

    /// <summary>Gets the book series the book is part of, with its position in each.</summary>
    public IReadOnlyList<AudiobookSeriesEntry> Series { get; init => field = value ?? []; } = [];

    /// <summary>Gets the publisher, or <c>null</c>.</summary>
    public string? Publisher { get; init; }

    /// <summary>Gets the language of the recording as a BCP 47 tag (<c>en</c>, <c>hr</c>), or <c>null</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets whether the recording is abridged, or <c>null</c> when nobody said.</summary>
    public bool? IsAbridged { get; init; }

    /// <summary>Gets the chapters on the book's timeline in order, or an empty list to keep the ones the files have.</summary>
    public IReadOnlyList<AudiobookChapterInfo> Chapters { get; init => field = value ?? []; } = [];
}
