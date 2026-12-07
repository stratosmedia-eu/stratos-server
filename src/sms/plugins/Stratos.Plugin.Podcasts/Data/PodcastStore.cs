// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Plugin.Podcasts.Model;

namespace Stratos.Plugin.Podcasts.Data;

/// <summary>The podcast store on either database: the Dapper calls are shared, the statements come from <see cref="PodcastSql"/>.</summary>
/// <param name="db">Opens connections to the server's database.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
internal sealed class PodcastStore(IDbConnectionFactory db, PodcastSql sql) : IPodcastStore
{
    /// <inheritdoc/>
    public async Task<Guid?> FindShowAsync(Guid libraryId, Uri feedUrl, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(feedUrl);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            sql.SelectShowIdByFeedUrl, new { LibraryId = libraryId, FeedUrl = feedUrl.AbsoluteUri }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<PodcastShow?> GetShowAsync(Guid showId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<ShowRow>(new CommandDefinition(sql.SelectShow, new { Id = showId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToShow();
    }

    /// <inheritdoc/>
    public async Task SaveShowAsync(PodcastShow show, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(show);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertShow, new
        {
            show.ShowId,
            show.LibraryId,
            FeedUrl = show.FeedUrl.AbsoluteUri,
            show.Author,
            show.Description,
            show.Language,
            Link = show.Link?.AbsoluteUri,
            ImageUrl = show.ImageUrl?.AbsoluteUri,
            show.IsExplicit,
            show.ETag,
            show.LastModified,
            show.LastRefreshedAt,
            show.NextRefreshAt,
            show.FailureCount,
            show.LastError,
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PodcastShow>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ShowRow>(new CommandDefinition(sql.SelectDueShows, new { Now = now, Limit = limit }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToShow())];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, Guid>> GetEpisodeIdsAsync(Guid showId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<EpisodeKeyRow>(new CommandDefinition(sql.SelectEpisodeIds, new { Id = showId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return rows.ToDictionary(row => row.FeedGuid, row => row.EpisodeId, StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public async Task<PodcastEpisode?> GetEpisodeAsync(Guid episodeId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<EpisodeRow>(new CommandDefinition(sql.SelectEpisode, new { Id = episodeId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEpisode();
    }

    /// <inheritdoc/>
    public async Task SaveEpisodeAsync(PodcastEpisode episode, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(episode);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertEpisode, new
        {
            episode.EpisodeId,
            episode.LibraryId,
            episode.ShowId,
            episode.FeedGuid,
            EnclosureUrl = episode.EnclosureUrl.AbsoluteUri,
            episode.EnclosureType,
            episode.EnclosureLength,
            episode.PublishedAt,
            episode.SeasonNumber,
            episode.EpisodeNumber,
            EpisodeType = episode.EpisodeType.ToString().ToLowerInvariant(),
            episode.IsExplicit,
            episode.Description,
            Link = episode.Link?.AbsoluteUri,
            ImageUrl = episode.ImageUrl?.AbsoluteUri,
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private static Uri? OptionalUri(string? value) => value is null ? null : new Uri(value, UriKind.Absolute);

    private sealed class ShowRow
    {
        public Guid ShowId { get; init; }

        public Guid LibraryId { get; init; }

        public string FeedUrl { get; init; } = string.Empty;

        public string? Author { get; init; }

        public string? Description { get; init; }

        public string? Language { get; init; }

        public string? Link { get; init; }

        public string? ImageUrl { get; init; }

        public bool? IsExplicit { get; init; }

        public string? Etag { get; init; }

        public string? LastModified { get; init; }

        public DateTimeOffset? LastRefreshedAt { get; init; }

        public DateTimeOffset NextRefreshAt { get; init; }

        public int FailureCount { get; init; }

        public string? LastError { get; init; }

        public PodcastShow ToShow() => new(ShowId, LibraryId, new Uri(FeedUrl, UriKind.Absolute))
        {
            Author = Author,
            Description = Description,
            Language = Language,
            Link = OptionalUri(Link),
            ImageUrl = OptionalUri(ImageUrl),
            IsExplicit = IsExplicit,
            ETag = Etag,
            LastModified = LastModified,
            LastRefreshedAt = LastRefreshedAt,
            NextRefreshAt = NextRefreshAt,
            FailureCount = FailureCount,
            LastError = LastError,
        };
    }

    private sealed class EpisodeKeyRow
    {
        public string FeedGuid { get; init; } = string.Empty;

        public Guid EpisodeId { get; init; }
    }

    private sealed class EpisodeRow
    {
        public Guid EpisodeId { get; init; }

        public Guid LibraryId { get; init; }

        public Guid ShowId { get; init; }

        public string FeedGuid { get; init; } = string.Empty;

        public string EnclosureUrl { get; init; } = string.Empty;

        public string? EnclosureType { get; init; }

        public long? EnclosureLength { get; init; }

        public DateTimeOffset? PublishedAt { get; init; }

        public int? SeasonNumber { get; init; }

        public int? EpisodeNumber { get; init; }

        public string EpisodeType { get; init; } = "full";

        public bool? IsExplicit { get; init; }

        public string? Description { get; init; }

        public string? Link { get; init; }

        public string? ImageUrl { get; init; }

        public PodcastEpisode ToEpisode() => new(EpisodeId, LibraryId, ShowId, FeedGuid, new Uri(EnclosureUrl, UriKind.Absolute))
        {
            EnclosureType = EnclosureType,
            EnclosureLength = EnclosureLength,
            PublishedAt = PublishedAt,
            SeasonNumber = SeasonNumber,
            EpisodeNumber = EpisodeNumber,
            EpisodeType = Enum.Parse<Model.EpisodeType>(EpisodeType, ignoreCase: true),
            IsExplicit = IsExplicit,
            Description = Description,
            Link = OptionalUri(Link),
            ImageUrl = OptionalUri(ImageUrl),
        };
    }
}
