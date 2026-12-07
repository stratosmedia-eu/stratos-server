// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Dapper;
using Stratos.Core.Database;
using Stratos.Plugin.Music.Analysis;

namespace Stratos.Plugin.Music.Data;

/// <summary>The analysis store on either database: the Dapper calls are shared, the statements come from <see cref="AnalysisSql"/>.</summary>
/// <param name="db">Opens connections to the server's database.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
internal sealed class AnalysisStore(IDbConnectionFactory db, AnalysisSql sql) : IAnalysisStore
{
    /// <inheritdoc/>
    public async Task<TrackAnalysis?> GetTrackAsync(Guid trackId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<TrackRow>(new CommandDefinition(
            sql.SelectTrack, new { Id = trackId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToAnalysis();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TrackAnalysis>> GetTracksAsync(IReadOnlyCollection<Guid> trackIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        if (trackIds.Count == 0)
        {
            return [];
        }

        // SQLite stores ids as lower-case text and takes the list as JSON; PostgreSQL takes an array.
        object ids = sql.IdsAsJson
            ? JsonSerializer.Serialize(trackIds.Select(id => id.ToString("D", CultureInfo.InvariantCulture)))
            : trackIds.ToArray();
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<TrackRow>(new CommandDefinition(
            sql.SelectTracks, new { Ids = ids }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToAnalysis())];
    }

    /// <inheritdoc/>
    public async Task SaveTrackAsync(TrackAnalysis analysis, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysis.DurationMs);
        if (!double.IsFinite(analysis.IntegratedLufs)
            || !double.IsFinite(analysis.LoudnessRangeLu)
            || analysis.TruePeakDbtp is { } peak && !double.IsFinite(peak))
        {
            throw new ArgumentOutOfRangeException(nameof(analysis), "Track loudness values must be finite.");
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertTrack, analysis, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<AlbumLoudness?> GetAlbumAsync(Guid albumId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<AlbumRow>(new CommandDefinition(
            sql.SelectAlbum, new { Id = albumId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToLoudness();
    }

    /// <inheritdoc/>
    public async Task SaveAlbumAsync(AlbumLoudness loudness, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(loudness);
        if (!double.IsFinite(loudness.IntegratedLufs)
            || loudness.TruePeakDbtp is { } peak && !double.IsFinite(peak))
        {
            throw new ArgumentOutOfRangeException(nameof(loudness), "Album loudness values must be finite.");
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertAlbum, loudness, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private sealed class TrackRow
    {
        public Guid TrackId { get; init; }

        public string AnalysisKey { get; init; } = string.Empty;

        public long DurationMs { get; init; }

        public double IntegratedLufs { get; init; }

        public double LoudnessRangeLu { get; init; }

        public double? TruePeakDbtp { get; init; }

        public byte[] WaveformPeaks { get; init; } = [];

        public DateTimeOffset AnalyzedAt { get; init; }

        public TrackAnalysis ToAnalysis() => new(TrackId, AnalysisKey, DurationMs, IntegratedLufs, LoudnessRangeLu, TruePeakDbtp, WaveformPeaks, AnalyzedAt);
    }

    private sealed class AlbumRow
    {
        public Guid AlbumId { get; init; }

        public double IntegratedLufs { get; init; }

        public double? TruePeakDbtp { get; init; }

        public int TrackCount { get; init; }

        public DateTimeOffset AnalyzedAt { get; init; }

        public AlbumLoudness ToLoudness() => new(AlbumId, IntegratedLufs, TruePeakDbtp, TrackCount, AnalyzedAt);
    }
}
