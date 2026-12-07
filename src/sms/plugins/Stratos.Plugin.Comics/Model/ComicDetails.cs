// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Comics.Model;

/// <summary>
/// What only a comic has, beside its item (<c>media_items</c>, kind <c>comicIssue</c>, child of a <c>comicSeries</c> item
/// when it lies in a series folder): numbering, reading direction, credits, and its pages in reading order.
/// </summary>
/// <param name="IssueId">The comic's item.</param>
/// <param name="LibraryId">Its library.</param>
/// <param name="Format">The kind of file.</param>
public sealed record ComicDetails(Guid IssueId, Guid LibraryId, ComicFormat Format)
{
    /// <summary>Gets the series name ComicInfo.xml gives, or <c>null</c>.</summary>
    public string? SeriesName { get; init; }

    /// <summary>Gets the cleaned ComicInfo series group, or <c>null</c>.</summary>
    public string? SeriesGroup { get; init; }

    /// <summary>Gets the cleaned ComicInfo story arc, or <c>null</c>.</summary>
    public string? StoryArc { get; init; }

    /// <summary>Gets the issue number as written (<c>1</c>, <c>12.5</c>, <c>Annual 1</c>), or <c>null</c>.</summary>
    public string? Number { get; init; }

    /// <summary>Gets the volume number, or <c>null</c>.</summary>
    public int? Volume { get; init; }

    /// <summary>Gets the summary as plain text, or <c>null</c>.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets the publisher, or <c>null</c>.</summary>
    public string? Publisher { get; init; }

    /// <summary>Gets the published date as <c>YYYY</c>, <c>YYYY-MM</c>, or <c>YYYY-MM-DD</c>, or <c>null</c>.</summary>
    public string? PublishedDate { get; init; }

    /// <summary>Gets the language (ISO code as ComicInfo gives it), or <c>null</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets whether it is manga (ComicInfo <c>Manga</c> is <c>Yes</c> or <c>YesAndRightToLeft</c>).</summary>
    public bool IsManga { get; init; }

    /// <summary>Gets which way the pages turn.</summary>
    public ReadingDirection Direction { get; init; } = ReadingDirection.Ltr;

    /// <summary>Gets the age rating as ComicInfo writes it (<c>Teen</c>, <c>M</c>), or <c>null</c>; mapped to a content rating later.</summary>
    public string? AgeRating { get; init; }

    /// <summary>Gets the people credited, in order within each role.</summary>
    public IReadOnlyList<ComicCredit> Credits { get; init => field = value ?? []; } = [];

    /// <summary>Gets the pages in reading order.</summary>
    public IReadOnlyList<ComicPage> Pages { get; init => field = value ?? []; } = [];
}
