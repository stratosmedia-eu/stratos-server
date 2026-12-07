// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Jobs;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Paging;

namespace Stratos.Database.Sqlite.Jobs;

/// <summary>The SQLite implementation of <see cref="IBackgroundJobStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class BackgroundJobStore(IDbConnectionFactory db) : IBackgroundJobStore
{
    private const string Select = $"SELECT {BackgroundJobRow.Columns} FROM background_jobs";

    // The pending-key index allows one queued or running job per kind and item: a second insert of the same work does nothing.
    private const string Insert = $"INSERT INTO background_jobs ({BackgroundJobRow.Columns}) VALUES ({BackgroundJobRow.Parameters}) ON CONFLICT DO NOTHING";

    private const string FindPending = """
        SELECT id FROM background_jobs WHERE kind = @Kind AND item_id = @ItemId AND state IN ('queued', 'running')
        """;

    // One writer at a time (README, "Connections"), so the claim needs no row lock.
    private const string Claim = $"""
        UPDATE background_jobs
        SET state = 'running', attempts = attempts + 1, started_at = @Now
        WHERE id = (
            SELECT q.id FROM background_jobs AS q
            WHERE q.state = 'queued' AND q.not_before <= @Now
              AND (q.kind IN (SELECT value FROM json_each(@AnyKinds))
                   OR (q.priority = 'high' AND q.kind IN (SELECT value FROM json_each(@HighKinds))))
            ORDER BY CASE q.priority WHEN 'high' THEN 0 WHEN 'normal' THEN 1 ELSE 2 END, q.created_at, q.id
            LIMIT 1)
        RETURNING {BackgroundJobRow.Columns}
        """;

    private const string ListOrder = " ORDER BY CASE state WHEN 'running' THEN 0 WHEN 'queued' THEN 1 ELSE 2 END, created_at DESC, id DESC";

    /// <inheritdoc/>
    public async Task<Guid> EnqueueAsync(BackgroundJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        var row = BackgroundJobRow.From(job);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        if (await connection.ExecuteAsync(new CommandDefinition(Insert, row, cancellationToken: cancellationToken)).ConfigureAwait(false) == 1)
        {
            return job.Id;
        }

        return await connection.QuerySingleAsync<Guid>(new CommandDefinition(FindPending, row, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<BackgroundJob?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<BackgroundJobRow>(new CommandDefinition(
            Select + " WHERE id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEntity();
    }

    /// <inheritdoc/>
    public async Task<int> RequeueInterruptedAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE background_jobs SET state = 'queued' WHERE state = 'running'", cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<BackgroundJob?> ClaimNextAsync(
        IReadOnlyCollection<string> anyPriorityKinds,
        IReadOnlyCollection<string> highPriorityKinds,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(anyPriorityKinds);
        ArgumentNullException.ThrowIfNull(highPriorityKinds);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<BackgroundJobRow>(new CommandDefinition(
            Claim,
            new { Now = now, AnyKinds = anyPriorityKinds.ToArray(), HighKinds = highPriorityKinds.ToArray() },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEntity();
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE background_jobs SET state = 'succeeded', finished_at = @Now, error = NULL WHERE id = @Id AND state = 'running'",
            new { Id = id, Now = now },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task FailAsync(Guid id, string message, DateTimeOffset? retryAt, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            retryAt is null
                ? "UPDATE background_jobs SET state = 'failed', error = @Error, finished_at = @Now WHERE id = @Id AND state = 'running'"
                : "UPDATE background_jobs SET state = 'queued', error = @Error, not_before = @RetryAt WHERE id = @Id AND state = 'running'",
            new { Id = id, Error = BackgroundJobRow.CutError(message), RetryAt = retryAt, Now = now },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task ReleaseAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE background_jobs SET state = 'queued', attempts = attempts - 1 WHERE id = @Id AND state = 'running' AND attempts > 0",
            new { Id = id },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> CountQueuedAsync(IReadOnlyCollection<string> kinds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(kinds);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var count = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT count(*) FROM background_jobs WHERE state = 'queued' AND kind IN (SELECT value FROM json_each(@Kinds))", new { Kinds = kinds.ToArray() }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return checked((int)count);
    }

    /// <inheritdoc/>
    public async Task<int> DeleteFinishedAsync(DateTimeOffset finishedBefore, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM background_jobs WHERE finished_at < @Before", new { Before = finishedBefore }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<BackgroundJob> Jobs, int Total)> ListAsync(BackgroundJobState? state, PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!page.IsValid)
        {
            throw new ArgumentException("The page request is out of range. Validate or normalize it first.", nameof(page));
        }

        var filter = state is null ? string.Empty : " WHERE state = @State";
        var parameters = new { State = state is { } value ? EnumText.ToText(value) : null, page.PageSize, page.Offset };
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var total = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT count(*) FROM background_jobs" + filter, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var rows = await connection.QueryAsync<BackgroundJobRow>(new CommandDefinition(
            Select + filter + ListOrder + " LIMIT @PageSize OFFSET @Offset", parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return ([.. rows.Select(row => row.ToEntity())], checked((int)total));
    }
}
