// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Ebooks.Data;

/// <summary>
/// The statements of <see cref="EbookStore"/> in one database's dialect. The text lives in the provider folders
/// (<c>Data/Postgres</c>, <c>Data/Sqlite</c>), so this plugin keeps its SQL per provider like the server does (D-15).
/// </summary>
/// <remarks>Every statement takes and returns the same parameters and columns in both dialects.</remarks>
internal sealed record EbookSql
{
    /// <summary>Gets the provider name (<c>postgres</c>, <c>sqlite</c>).</summary>
    public required string Provider { get; init; }

    /// <summary>Gets the insert of an author that does nothing when the key is taken.</summary>
    public required string InsertAuthorIfNew { get; init; }

    /// <summary>Gets the select of an author by library and identity key.</summary>
    public required string SelectAuthorByKey { get; init; }

    /// <summary>Gets the select of an author by ID.</summary>
    public required string SelectAuthor { get; init; }

    /// <summary>Gets the select of a library's authors by sort name.</summary>
    public required string SelectAuthors { get; init; }

    /// <summary>Gets the insert of a book series that does nothing when the key is taken.</summary>
    public required string InsertSeriesIfNew { get; init; }

    /// <summary>Gets the select of a book series by library and identity key.</summary>
    public required string SelectSeriesByKey { get; init; }

    /// <summary>Gets the select of a book series by ID.</summary>
    public required string SelectSeries { get; init; }

    /// <summary>Gets the insert or update of a book's details.</summary>
    public required string UpsertBook { get; init; }

    /// <summary>Gets the select of a book's details (<c>@Id</c>).</summary>
    public required string SelectBook { get; init; }

    /// <summary>Gets the delete of a book's authors (<c>@Id</c>).</summary>
    public required string DeleteBookAuthors { get; init; }

    /// <summary>Gets the insert of one author of a book.</summary>
    public required string InsertBookAuthor { get; init; }

    /// <summary>Gets the select of a book's authors in credit order (<c>@Id</c>).</summary>
    public required string SelectBookAuthors { get; init; }

    /// <summary>Gets the delete of a book's series entries (<c>@Id</c>).</summary>
    public required string DeleteBookSeries { get; init; }

    /// <summary>Gets the insert of one series entry of a book.</summary>
    public required string InsertBookSeries { get; init; }

    /// <summary>Gets the select of a book's series entries (<c>@Id</c>).</summary>
    public required string SelectBookSeries { get; init; }

    /// <summary>Gets the delete of a library's authors no book credits (<c>@LibraryId</c>).</summary>
    public required string DeleteUnusedAuthors { get; init; }

    /// <summary>Gets the delete of a library's book series no book is in (<c>@LibraryId</c>).</summary>
    public required string DeleteUnusedSeries { get; init; }

    /// <summary>Gets the insert or update of a profile's reading position.</summary>
    public required string UpsertReadingProgress { get; init; }

    /// <summary>Gets the select of a profile's reading position for one book.</summary>
    public required string SelectReadingProgress { get; init; }

    /// <summary>Gets the select of unfinished reading positions for one profile, newest first.</summary>
    public required string ListContinueReading { get; init; }
}
