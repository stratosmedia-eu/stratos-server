// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Audiobooks.Data;

/// <summary>
/// The statements of <see cref="AudiobookStore"/> in one database's dialect. The text lives in the provider folders
/// (<c>Data/Postgres</c>, <c>Data/Sqlite</c>), so this plugin keeps its SQL per provider like the server does (D-15).
/// </summary>
/// <remarks>Every statement takes and returns the same parameters and columns in both dialects.</remarks>
internal sealed record AudiobookSql
{
    /// <summary>Gets the provider name (<c>postgres</c>, <c>sqlite</c>).</summary>
    public required string Provider { get; init; }

    /// <summary>Gets the insert of a person that does nothing when the key is taken.</summary>
    public required string InsertPersonIfNew { get; init; }

    /// <summary>Gets the select of a person by library and identity key.</summary>
    public required string SelectPersonByKey { get; init; }

    /// <summary>Gets the select of a person by ID.</summary>
    public required string SelectPerson { get; init; }

    /// <summary>Gets the select of a library's people by sort name.</summary>
    public required string SelectPeople { get; init; }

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

    /// <summary>Gets the delete of a book's people (<c>@Id</c>).</summary>
    public required string DeleteBookPeople { get; init; }

    /// <summary>Gets the insert of one credit of a book.</summary>
    public required string InsertBookPerson { get; init; }

    /// <summary>Gets the select of a book's people by role and credit order (<c>@Id</c>).</summary>
    public required string SelectBookPeople { get; init; }

    /// <summary>Gets the delete of a book's series entries (<c>@Id</c>).</summary>
    public required string DeleteBookSeries { get; init; }

    /// <summary>Gets the insert of one series entry of a book.</summary>
    public required string InsertBookSeries { get; init; }

    /// <summary>Gets the select of a book's series entries (<c>@Id</c>).</summary>
    public required string SelectBookSeries { get; init; }

    /// <summary>Gets the delete of a book's files (<c>@Id</c>).</summary>
    public required string DeleteFiles { get; init; }

    /// <summary>Gets the insert of one file of a book.</summary>
    public required string InsertFile { get; init; }

    /// <summary>Gets the select of a book's files in playing order (<c>@Id</c>).</summary>
    public required string SelectFiles { get; init; }

    /// <summary>Gets the delete of a book's chapters (<c>@Id</c>).</summary>
    public required string DeleteChapters { get; init; }

    /// <summary>Gets the insert of one chapter.</summary>
    public required string InsertChapter { get; init; }

    /// <summary>Gets the select of a book's chapters in order (<c>@Id</c>).</summary>
    public required string SelectChapters { get; init; }

    /// <summary>Gets the delete of a library's people that no book credits (<c>@LibraryId</c>).</summary>
    public required string DeleteUnusedPeople { get; init; }

    /// <summary>Gets the delete of a library's book series that no book is in (<c>@LibraryId</c>).</summary>
    public required string DeleteUnusedSeries { get; init; }
}
