// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Photos.Data;

/// <summary>
/// The statements of the photo store and queries in one database's dialect. The text lives in the provider folders
/// (<c>Data/Postgres</c>, <c>Data/Sqlite</c>), so this plugin keeps its SQL per provider like the server does (D-15).
/// </summary>
/// <remarks>Every statement takes and returns the same parameters and columns in both dialects.</remarks>
internal sealed record PhotoSql
{
    /// <summary>Gets the provider name (<c>postgres</c>, <c>sqlite</c>).</summary>
    public required string Provider { get; init; }

    /// <summary>Gets how a list of library IDs is passed as <c>@LibraryIds</c> (an array in PostgreSQL, JSON in SQLite).</summary>
    public required Func<IReadOnlyCollection<Guid>, object> IdList { get; init; }

    /// <summary>Gets the insert or update of a photo's details.</summary>
    public required string UpsertPhoto { get; init; }

    /// <summary>Gets the select of a photo's details (<c>@Id</c>).</summary>
    public required string SelectPhoto { get; init; }

    /// <summary>Gets the page of the timeline of the given libraries (<c>@LibraryIds</c>, <c>@Offset</c>, <c>@Limit</c>), newest first, each row with the total.</summary>
    public required string SelectTimeline { get; init; }

    /// <summary>Gets the albums of the given libraries (<c>@LibraryIds</c>) with their counts and dates, newest first.</summary>
    public required string SelectAlbums { get; init; }
}
