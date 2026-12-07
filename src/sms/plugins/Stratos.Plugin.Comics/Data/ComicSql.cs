// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Comics.Data;

/// <summary>
/// The statements of <see cref="ComicStore"/> in one database's dialect. The text lives in the provider folders
/// (<c>Data/Postgres</c>, <c>Data/Sqlite</c>), so this plugin keeps its SQL per provider like the server does (D-15).
/// </summary>
/// <remarks>Every statement takes and returns the same parameters and columns in both dialects.</remarks>
internal sealed record ComicSql
{
    /// <summary>Gets the provider name (<c>postgres</c>, <c>sqlite</c>).</summary>
    public required string Provider { get; init; }

    /// <summary>Gets the insert or update of an issue's details.</summary>
    public required string UpsertIssue { get; init; }

    /// <summary>Gets the select of an issue's details (<c>@Id</c>).</summary>
    public required string SelectIssue { get; init; }

    /// <summary>Gets every issue's collection fields in a library (<c>@LibraryId</c>).</summary>
    public required string ListCollectionFields { get; init; }

    /// <summary>Gets the delete of an issue's credits (<c>@Id</c>).</summary>
    public required string DeleteCredits { get; init; }

    /// <summary>Gets the insert of one credit.</summary>
    public required string InsertCredit { get; init; }

    /// <summary>Gets the select of an issue's credits in order (<c>@Id</c>).</summary>
    public required string SelectCredits { get; init; }

    /// <summary>Gets the delete of an issue's pages (<c>@Id</c>).</summary>
    public required string DeletePages { get; init; }

    /// <summary>Gets the insert of one page.</summary>
    public required string InsertPage { get; init; }

    /// <summary>Gets the select of an issue's pages in reading order (<c>@Id</c>).</summary>
    public required string SelectPages { get; init; }

    /// <summary>Gets the upsert of one profile's page position.</summary>
    public required string UpsertReadingProgress { get; init; }

    /// <summary>Gets one profile's page position (<c>@ProfileId</c>, <c>@IssueId</c>).</summary>
    public required string SelectReadingProgress { get; init; }

    /// <summary>Gets unfinished page positions for one profile, newest first (<c>@ProfileId</c>, <c>@Limit</c>).</summary>
    public required string ListContinueReading { get; init; }
}
