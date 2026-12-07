// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Stratos.Core.Collections;
using Stratos.Core.Database;
using Stratos.Plugin.Comics.Model;

namespace Stratos.Plugin.Comics.Data;

/// <summary>The comic store on either database: the Dapper calls are shared, the statements come from <see cref="ComicSql"/>.</summary>
/// <param name="db">Opens connections to the server's database.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
internal sealed class ComicStore(IDbConnectionFactory db, ComicSql sql) : IComicStore
{
    /// <inheritdoc/>
    public async Task SaveIssueAsync(ComicDetails issue, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(issue);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.UpsertIssue, new
        {
            issue.IssueId,
            issue.LibraryId,
            Format = issue.Format.ToString().ToLowerInvariant(),
            issue.SeriesName,
            issue.SeriesGroup,
            issue.StoryArc,
            issue.Number,
            issue.Volume,
            issue.Summary,
            issue.Publisher,
            issue.PublishedDate,
            issue.Language,
            issue.IsManga,
            Direction = issue.Direction.ToString().ToLowerInvariant(),
            issue.AgeRating,
        }, cancellationToken).ConfigureAwait(false);
        var key = new { Id = issue.IssueId };
        await ExecuteAsync(connection, transaction, sql.DeleteCredits, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertCredit,
            issue.Credits.Select((credit, position) => new { issue.IssueId, Position = position, credit.Role, credit.Name }).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.DeletePages, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertPage,
            issue.Pages.Select((page, position) => new
            {
                issue.IssueId,
                Position = position,
                page.EntryName,
                page.SizeBytes,
                Type = char.ToLowerInvariant(page.Type.ToString()[0]) + page.Type.ToString()[1..],
                page.IsDoublePage,
                page.Width,
                page.Height,
            }).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<ComicDetails?> GetIssueAsync(Guid issueId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var key = new { Id = issueId };
        var row = await connection.QuerySingleOrDefaultAsync<IssueRow>(new CommandDefinition(sql.SelectIssue, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var credits = await connection.QueryAsync<CreditRow>(new CommandDefinition(sql.SelectCredits, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var pages = await connection.QueryAsync<PageRow>(new CommandDefinition(sql.SelectPages, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return new ComicDetails(row.IssueId, row.LibraryId, Enum.Parse<ComicFormat>(row.Format, ignoreCase: true))
        {
            SeriesName = row.SeriesName,
            SeriesGroup = row.SeriesGroup,
            StoryArc = row.StoryArc,
            Number = row.Number,
            Volume = row.Volume,
            Summary = row.Summary,
            Publisher = row.Publisher,
            PublishedDate = row.PublishedDate,
            Language = row.Language,
            IsManga = row.IsManga,
            Direction = Enum.Parse<ReadingDirection>(row.Direction, ignoreCase: true),
            AgeRating = row.AgeRating,
            Credits = [.. credits.Select(credit => new ComicCredit(credit.Role, credit.Name))],
            Pages = [.. pages.Select(page => new ComicPage(page.EntryName, page.SizeBytes)
            {
                Type = Enum.Parse<PageType>(page.Type, ignoreCase: true),
                IsDoublePage = page.IsDoublePage,
                Width = page.Width,
                Height = page.Height,
            })],
        };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CollectionGroup>> ListCollectionGroupsAsync(Guid libraryId, string sourceKind, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceKind);
        var field = sourceKind switch
        {
            CollectionSource.ComicStoryArc => "StoryArc",
            CollectionSource.ComicSeriesGroup => "SeriesGroup",
            _ => throw new ArgumentOutOfRangeException(nameof(sourceKind), sourceKind, "Unknown comic collection source."),
        };

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<CollectionFieldRow>(
            new CommandDefinition(sql.ListCollectionFields, new { LibraryId = libraryId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows
            .Select(row => (Key: field == "StoryArc" ? row.StoryArc : row.SeriesGroup, row.IssueId))
            .Where(pair => pair.Key is not null)
            .GroupBy(pair => pair.Key!, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new CollectionGroup(group.Key, [.. group.Select(pair => pair.IssueId).Order()]))];
    }

    /// <inheritdoc/>
    public async Task SaveReadingProgressAsync(ComicReadingProgress progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertReadingProgress, new
        {
            progress.ProfileId, progress.IssueId, progress.Page, progress.PageCount,
            UpdatedAt = progress.UpdatedAt.ToUniversalTime(),
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<ComicReadingProgress?> GetReadingProgressAsync(Guid profileId, Guid issueId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<ProgressRow>(
            new CommandDefinition(sql.SelectReadingProgress, new { ProfileId = profileId, IssueId = issueId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToProgress();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ComicReadingProgress>> ListContinueReadingAsync(Guid profileId, int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ProgressRow>(
            new CommandDefinition(sql.ListContinueReading, new { ProfileId = profileId, Limit = limit }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToProgress())];
    }

    private static async Task ExecuteAsync(DbConnection connection, DbTransaction transaction, string statement, object parameters, CancellationToken cancellationToken)
    {
        // A list with no rows inserts nothing; Dapper would still run the statement once per element, so none.
        if (parameters is Array { Length: 0 })
        {
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(statement, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private sealed class IssueRow
    {
        public Guid IssueId { get; init; }

        public Guid LibraryId { get; init; }

        public string Format { get; init; } = "cbz";

        public string? SeriesName { get; init; }

        public string? SeriesGroup { get; init; }

        public string? StoryArc { get; init; }

        public string? Number { get; init; }

        public int? Volume { get; init; }

        public string? Summary { get; init; }

        public string? Publisher { get; init; }

        public string? PublishedDate { get; init; }

        public string? Language { get; init; }

        public bool IsManga { get; init; }

        public string Direction { get; init; } = "ltr";

        public string? AgeRating { get; init; }
    }

    private sealed class CollectionFieldRow
    {
        public Guid IssueId { get; init; }

        public string? SeriesGroup { get; init; }

        public string? StoryArc { get; init; }
    }

    private sealed class CreditRow
    {
        public string Role { get; init; } = string.Empty;

        public string Name { get; init; } = string.Empty;
    }

    private sealed class PageRow
    {
        public string EntryName { get; init; } = string.Empty;

        public long SizeBytes { get; init; }

        public string Type { get; init; } = "story";

        public bool IsDoublePage { get; init; }

        public int? Width { get; init; }

        public int? Height { get; init; }
    }

    private sealed class ProgressRow
    {
        public Guid ProfileId { get; init; }

        public Guid IssueId { get; init; }

        public int Page { get; init; }

        public int PageCount { get; init; }

        public DateTimeOffset UpdatedAt { get; init; }

        public ComicReadingProgress ToProgress() => new(ProfileId, IssueId, Page, PageCount, UpdatedAt);
    }
}
