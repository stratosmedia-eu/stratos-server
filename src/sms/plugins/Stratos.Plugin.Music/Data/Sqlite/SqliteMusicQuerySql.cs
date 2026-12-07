// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Stratos.Plugin.Music.Data.Postgres;
using Stratos.Plugin.Music.Queries;

namespace Stratos.Plugin.Music.Data.Sqlite;

/// <summary>
/// The read statements of the music API in SQLite (D-15): PostgreSQL's (the reference), with the three differences
/// SQLite needs spelled out here, so the two cannot drift apart elsewhere.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A list parameter is one JSON array: <c>= ANY(@Ids)</c> becomes <c>IN (SELECT value FROM json_each(@Ids))</c>.</item>
/// <item>Lower case for every letter: <c>lower(</c> becomes <c>stratos_lower(</c> (SQLite's own knows ASCII only).</item>
/// <item><c>strpos(a, b)</c> becomes <c>instr(a, b)</c>.</item>
/// </list>
/// </remarks>
internal static class SqliteMusicQuerySql
{
    /// <summary>Gets the statements.</summary>
    public static MusicQuerySql Instance { get; } = Translate(PostgresMusicQuerySql.Instance);

    /// <summary>Rewrites PostgreSQL's statements in SQLite's terms.</summary>
    /// <param name="postgres">The reference statements.</param>
    /// <returns>SQLite's statements.</returns>
    internal static MusicQuerySql Translate(MusicQuerySql postgres) => new()
    {
        IdList = ids => JsonSerializer.Serialize(ids.Select(id => id.ToString("D", CultureInfo.InvariantCulture))),
        SelectArtists = Rewrite(postgres.SelectArtists),
        SelectArtist = Rewrite(postgres.SelectArtist),
        SelectAlbums = Rewrite(postgres.SelectAlbums),
        AlbumOrder = postgres.AlbumOrder.ToDictionary(pair => pair.Key, pair => Rewrite(pair.Value)),
        Page = postgres.Page,
        SelectAlbumArtists = Rewrite(postgres.SelectAlbumArtists),
        SelectGenres = Rewrite(postgres.SelectGenres),
        SelectDiscs = Rewrite(postgres.SelectDiscs),
        SelectAlbumTracks = Rewrite(postgres.SelectAlbumTracks),
        SelectTracks = Rewrite(postgres.SelectTracks),
        SelectTrackArtists = Rewrite(postgres.SelectTrackArtists),
        SelectGenreCounts = Rewrite(postgres.SelectGenreCounts),
        SelectRecentlyPlayed = Rewrite(postgres.SelectRecentlyPlayed),
        SelectPlaylists = Rewrite(postgres.SelectPlaylists),
    };

    private static string Rewrite(string statement) => System.Text.RegularExpressions.Regex
        .Replace(statement, @"= ANY\((@\w+)\)", "IN (SELECT value FROM json_each($1))")
        .Replace("lower(", "stratos_lower(", StringComparison.Ordinal)
        .Replace("strpos(", "instr(", StringComparison.Ordinal)
        .Replace("COLLATE \"und-x-icu\"", "COLLATE stratos_unicode", StringComparison.Ordinal);
}
