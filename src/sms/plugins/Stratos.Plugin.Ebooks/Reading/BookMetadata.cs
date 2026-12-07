// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Ebooks.Reading;

/// <summary>What an ebook file says about itself (EPUB package document, PDF XMP), cleaned. Everything may be missing.</summary>
public sealed record BookMetadata
{
    /// <summary>Gets metadata that knows nothing.</summary>
    public static BookMetadata Empty { get; } = new();

    /// <summary>Gets the title, or <c>null</c>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the sort title (EPUB <c>file-as</c>), or <c>null</c>.</summary>
    public string? SortTitle { get; init; }

    /// <summary>Gets the authors in credit order, each with its sort name when the file has one.</summary>
    public IReadOnlyList<(string Name, string? SortName)> Authors { get; init; } = [];

    /// <summary>Gets the publisher, or <c>null</c>.</summary>
    public string? Publisher { get; init; }

    /// <summary>Gets the published date as <c>YYYY</c>, <c>YYYY-MM</c>, or <c>YYYY-MM-DD</c>, or <c>null</c>.</summary>
    public string? PublishedDate { get; init; }

    /// <summary>Gets the language, or <c>null</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the ISBN, digits only (and a final <c>X</c>), or <c>null</c>.</summary>
    public string? Isbn { get; init; }

    /// <summary>Gets the description as plain text, or <c>null</c>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the book series and the position in it, or <c>null</c>.</summary>
    public (string Name, string? Position)? Series { get; init; }

    /// <summary>Gets the number of pages, or <c>null</c>.</summary>
    public int? PageCount { get; init; }

    /// <summary>Gets the published year, or <c>null</c>.</summary>
    public int? Year => PublishedDate is { Length: >= 4 } date && int.TryParse(date.AsSpan(0, 4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var year) ? year : null;
}
