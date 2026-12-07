// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Ebooks.Model;

/// <summary>What only an ebook has, beside its item (<c>media_items</c>, kind <c>book</c>).</summary>
/// <param name="BookId">The book's item.</param>
/// <param name="LibraryId">Its library.</param>
/// <param name="Format">The kind of file.</param>
public sealed record EbookDetails(Guid BookId, Guid LibraryId, BookFormat Format)
{
    /// <summary>Gets the subtitle, or <c>null</c>.</summary>
    public string? Subtitle { get; init; }

    /// <summary>Gets the publisher, or <c>null</c>.</summary>
    public string? Publisher { get; init; }

    /// <summary>Gets the published date as <c>YYYY</c>, <c>YYYY-MM</c>, or <c>YYYY-MM-DD</c>, or <c>null</c>.</summary>
    public string? PublishedDate { get; init; }

    /// <summary>Gets the language (BCP 47), or <c>null</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the ISBN (10 or 13 digits, no separators), or <c>null</c>.</summary>
    public string? Isbn { get; init; }

    /// <summary>Gets the description as plain text, or <c>null</c>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the number of pages (PDF), or <c>null</c>.</summary>
    public int? PageCount { get; init; }

    /// <summary>Gets the authors in credit order.</summary>
    public IReadOnlyList<Guid> AuthorIds { get; init => field = value ?? []; } = [];

    /// <summary>Gets the book series the book is part of, with its position in each.</summary>
    public IReadOnlyList<BookSeriesEntry> Series { get; init => field = value ?? []; } = [];
}
