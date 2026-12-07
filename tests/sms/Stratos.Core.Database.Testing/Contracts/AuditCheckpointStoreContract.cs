// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Audit;
using Stratos.Core.Database.Testing.Audit;
using Stratos.Core.Ids;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IAuditCheckpointStore"/> must have on every database provider (AUD-02), and the verifier run against
/// the provider's real tables: checkpoints round-trip and stay append-only, a chain with its checkpoints verifies, and changes made
/// directly in the database (past the table protection) are found. Each provider's test project derives one class.
/// </summary>
/// <remarks>
/// Tests of a class share one database and run one after another, so each starts by purging the entries; checkpoints cannot be
/// deleted, so all tests sign with one key.
/// </remarks>
/// <param name="database">The database of the deriving test class.</param>
public abstract class AuditCheckpointStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly HmacAuditSigner _signer = new();
    private static readonly AuditPurgeCutoffs _everything = new(long.MaxValue, long.MaxValue, long.MaxValue, 0);

    /// <summary>Verifies that a checkpoint comes back as written, and that a second one for the same entry is not added.</summary>
    [Fact]
    public async Task AddAsync_ThenRead_RoundTripsAndRefusesTheSameSeq()
    {
        // Arrange
        var (store, checkpoints) = await ClearAsync();
        await store.AppendAsync(Draft(1_000), Cancel);
        var head = await store.ReadHeadAsync(Cancel) ?? throw new InvalidOperationException("The trail has an entry.");
        var checkpoint = AuditCheckpoints.Sign(Guid.CreateVersion7(), head, 42, _signer);

        // Act
        var added = await checkpoints.AddAsync(checkpoint, Cancel);
        var again = await checkpoints.AddAsync(checkpoint with { Id = Guid.CreateVersion7() }, Cancel);
        var latest = await checkpoints.ReadLatestAsync(Cancel);
        var all = await checkpoints.ReadAllAsync(Cancel);

        // Assert
        added.Should().BeTrue();
        again.Should().BeFalse();
        latest.Should().BeEquivalentTo(checkpoint);
        all.Should().ContainSingle(each => each.Seq == checkpoint.Seq);
        all.Select(each => each.Seq).Should().BeInAscendingOrder();
    }

    /// <summary>Verifies that a checkpoint cannot be changed or deleted, not even by the retention job's flag.</summary>
    /// <param name="statement">The direct change that must fail.</param>
    [Theory]
    [InlineData("UPDATE audit_checkpoints SET redacted_count = 0")]
    [InlineData("DELETE FROM audit_checkpoints")]
    public async Task DirectChange_Checkpoints_Fails(string statement)
    {
        // Arrange
        var (store, _) = await ClearAsync();
        await store.AppendAsync(Draft(1_000), Cancel);
        await (await WriterAsync()).WriteAsync(Cancel);
        await using var connection = await OpenConnectionAsync();
        await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_maintenance SET active = (1 = 1)");

        // Act
        var act = () => Dapper.SqlMapper.ExecuteAsync(connection, statement);

        // Assert
        (await act.Should().ThrowAsync<System.Data.Common.DbException>()).Which.Message.Should().Contain("append-only");
        await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_maintenance SET active = (1 = 0)");
    }

    /// <summary>
    /// Verifies that an anchor (what lets a gap in the chain verify) cannot be added outside the retention job, nor changed or
    /// deleted at all, while the purge still adds its anchors.
    /// </summary>
    /// <param name="statement">The direct change that must fail.</param>
    [Theory]
    [InlineData("INSERT INTO audit_anchors (after_seq, purged_hash, purged_count, created_at_ms) SELECT seq + 1000, entry_hash, 1, 1 FROM audit_entries ORDER BY seq DESC LIMIT 1")]
    [InlineData("UPDATE audit_anchors SET purged_count = purged_count + 1")]
    [InlineData("DELETE FROM audit_anchors")]
    public async Task DirectChange_Anchors_FailsOutsideThePurge(string statement)
    {
        // Arrange
        var (store, _) = await ClearAsync();
        await store.AppendAsync(Draft(1_000), Cancel);
        await store.PurgeAsync(_everything, Later(), Cancel);
        await store.AppendAsync(Draft(1_001), Cancel);
        var anchors = (await store.ReadAnchorsAsync(Cancel)).Count;
        await using var connection = await OpenConnectionAsync();

        // Act
        var act = () => Dapper.SqlMapper.ExecuteAsync(connection, statement);

        // Assert
        (await act.Should().ThrowAsync<System.Data.Common.DbException>()).Which.Message.Should().Contain("append-only");
        (await store.ReadAnchorsAsync(Cancel)).Should().HaveCount(anchors);
        await store.PurgeAsync(_everything, Later(), Cancel);
        (await store.ReadAnchorsAsync(Cancel)).Should().HaveCount(anchors + 1, "the purge still adds its anchor");
    }

    /// <summary>
    /// Verifies the verifier on the provider: the chain with its checkpoints verifies, also after a purge; a field changed in the
    /// database is found at its entry; a redaction flag set by hand is found as unrecorded (owner's rule R3).
    /// </summary>
    [Fact]
    public async Task VerifyAsync_ProviderTables_FindsDirectChanges()
    {
        // Arrange
        var (store, checkpoints) = await ClearAsync();
        var appended = new List<AuditEntry>();
        for (var i = 0; i < 6; i++)
        {
            appended.Add(await store.AppendAsync(Draft(1_000 + i), Cancel));
        }

        await (await WriterAsync()).WriteAsync(Cancel);
        var verifier = new AuditVerifier(store, checkpoints, _signer);

        // Act
        var intact = (await verifier.VerifyAsync(null, Cancel)).Value;
        await store.PurgeAsync(new AuditPurgeCutoffs(appended[1].Draft.OccurredAtMs + 1, 0, 0, 0), Later(), Cancel);
        var afterPurge = (await verifier.VerifyAsync(null, Cancel)).Value;
        await ChangeAsync("UPDATE audit_entries SET reason_code = 'forged' WHERE seq = @Seq", appended[3].Seq);
        var changed = (await verifier.VerifyAsync(null, Cancel)).Value;
        await ChangeAsync("UPDATE audit_entries SET redacted = (1 = 1) WHERE seq = @Seq", appended[2].Seq);
        var flagged = (await verifier.VerifyAsync(null, Cancel)).Value;

        // Assert
        intact.Intact.Should().BeTrue();
        afterPurge.Intact.Should().BeTrue();
        afterPurge.EntriesChecked.Should().Be(4);
        (changed.FirstBrokenSeq, changed.Reason).Should().Be((appended[3].Seq, AuditBreakReason.EntryChanged));
        (flagged.FirstBrokenSeq, flagged.Reason).Should().Be((appended[2].Seq, AuditBreakReason.RedactionUnrecorded));
    }

    private static AuditEntryDraft Draft(long occurredAtMs) => new(
        Guid.CreateVersion7(), occurredAtMs, AuditTrail.Basic, AuditEventTypes.SettingChanged, AuditResult.Success, null,
        AuditActorKind.Admin, null, null, null, null, null, null, Guid.CreateVersion7(), "{}", "test");

    private async Task<AuditCheckpointWriter> WriterAsync() => new(
        await GetAsync<IAuditStore>(), await GetAsync<IAuditCheckpointStore>(), _signer, new UuidV7Generator(TimeProvider.System), TimeProvider.System);

    // A purge that removes a checkpoint's entry is at least the shortest retention after the checkpoint (AUD-02c.1); the
    // tests' purges run "a week later", so the checkpoints earlier tests left in this database keep verifying.
    private static long Later() => (TimeProvider.System.GetUtcNow() + AuditRetentionPolicy.ShortestRetention).ToUnixTimeMilliseconds();

    private async Task<(IAuditStore Store, IAuditCheckpointStore Checkpoints)> ClearAsync()
    {
        var store = await GetAsync<IAuditStore>();
        await store.PurgeAsync(_everything, Later(), Cancel);
        return (store, await GetAsync<IAuditCheckpointStore>());
    }

    // As someone with the table owner's rights could, past the trigger (AUD-01b): the chain is the check that remains.
    private async Task ChangeAsync(string statement, long seq)
    {
        await using var connection = await OpenConnectionAsync();
        await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_maintenance SET active = (1 = 1)");
        await Dapper.SqlMapper.ExecuteAsync(connection, statement, new { Seq = seq });
        await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_maintenance SET active = (1 = 0)");
    }
}
