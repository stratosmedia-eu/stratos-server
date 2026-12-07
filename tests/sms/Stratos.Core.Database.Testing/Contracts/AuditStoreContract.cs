// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Audit;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IAuditStore"/> must have on every database provider (AUD-01): gapless sequence numbers under
/// parallel appends, a hash chain that verifies, no way to change or delete an entry except the purge, and a purge that honours
/// each retention and leaves a chain that still verifies from its anchors. Each provider's test project derives one class.
/// </summary>
/// <remarks>Tests of a class share one database and run one after another, so each starts by purging everything.</remarks>
/// <param name="database">The database of the deriving test class.</param>
public abstract class AuditStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly AuditPurgeCutoffs _everything = new(long.MaxValue, long.MaxValue, long.MaxValue, 0);
    private const int MaxParallelAppends = 8;

    /// <summary>Verifies that 50 parallel appends get 50 consecutive sequence numbers and a chain that verifies.</summary>
    [Fact]
    public async Task AppendAsync_FiftyParallelAppends_SequenceHasNoGapsAndChainVerifies()
    {
        // Arrange
        var store = await GetAsync<IAuditStore>();
        await ClearAsync(store);

        // Act
        using var parallelLimit = new SemaphoreSlim(MaxParallelAppends);
        var appended = await Task.WhenAll(Enumerable.Range(0, 50).Select(async i =>
        {
            await parallelLimit.WaitAsync(Cancel);
            try
            {
                return await store.AppendAsync(NewDraft(i), Cancel);
            }
            finally
            {
                parallelLimit.Release();
            }
        }));
        var all = await ReadAllAsync(store);

        // Assert
        appended.Select(entry => entry.Seq).Order().Should().BeEquivalentTo(Enumerable.Range((int)all[0].Seq, 50).Select(i => (long)i), options => options.WithStrictOrdering());
        all.Should().HaveCount(50);
        (await VerifyAsync(store)).Should().BeEmpty();
    }

    /// <summary>Verifies that every field of a draft comes back as written, including the empty ones, with the hash of the canonical form.</summary>
    [Fact]
    public async Task AppendAsync_ThenRead_ReturnsEveryFieldAndAMatchingHash()
    {
        // Arrange
        var store = await GetAsync<IAuditStore>();
        await ClearAsync(store);
        var full = NewDraft(1) with
        {
            ReasonCode = "badPassword", ActorId = Guid.CreateVersion7(), ProfileId = Guid.CreateVersion7(), SubjectType = "library",
            SubjectId = Guid.CreateVersion7(), SourceIp = "192.0.2.0", ClientFamily = "Firefox", DetailsJson = """{"key":"x"}""",
        };
        var sparse = NewDraft(2);

        // Act
        await store.AppendAsync(full, Cancel);
        await store.AppendAsync(sparse, Cancel);
        var all = await ReadAllAsync(store);

        // Assert
        all.Select(entry => entry.Draft).Should().BeEquivalentTo([full, sparse], options => options.WithStrictOrdering());
        all.Should().OnlyContain(entry => AuditChain.HashMatches(entry) && !entry.Redacted && entry.SchemaVersion == AuditChain.SchemaVersion);
        all[1].PrevHash.Should().Equal(all[0].EntryHash);
    }

    /// <summary>Verifies that the store offers no member that changes or deletes an entry other than the purge.</summary>
    [Fact]
    public void Interface_AuditStore_OffersNoUpdateOrDelete()
    {
        // Arrange / Act
        var names = typeof(IAuditStore).GetMethods().Select(method => method.Name).Order().ToArray();

        // Assert
        names.Should().Equal("AppendAsync", "PurgeAsync", "ReadAnchorsAsync", "ReadHeadAsync", "ReadPageAsync", "ReadRangeAsync");
    }

    /// <summary>
    /// Verifies that the purge deletes each kind of entry by its own retention (basic, extended, downloads), clears the full address
    /// of old failed sign-ins without redacting them (it is outside the hash, owner's rule R2), and that the chain still verifies
    /// from the anchors it leaves.
    /// </summary>
    [Fact]
    public async Task PurgeAsync_EachRetention_DeletesWholeEntriesAndChainStillVerifies()
    {
        // Arrange
        var store = await GetAsync<IAuditStore>();
        await ClearAsync(store);
        var basicOld = await store.AppendAsync(Draft(50, AuditTrail.Basic, AuditEventTypes.AccountCreated), Cancel);
        var basicNew = await store.AppendAsync(Draft(150, AuditTrail.Basic, AuditEventTypes.AccountCreated), Cancel);
        var extendedOld = await store.AppendAsync(Draft(150, AuditTrail.Extended, AuditEventTypes.FileOperation), Cancel);
        var extendedNew = await store.AppendAsync(Draft(250, AuditTrail.Extended, AuditEventTypes.FileOperation), Cancel);
        var downloadOld = await store.AppendAsync(Draft(250, AuditTrail.Extended, AuditEventTypes.ItemDownloaded), Cancel);
        var downloadNew = await store.AppendAsync(Draft(350, AuditTrail.Extended, AuditEventTypes.ItemDownloaded), Cancel);
        var failedOld = await store.AppendAsync(Draft(350, AuditTrail.Basic, AuditEventTypes.SignInFailed) with { SourceIp = "192.0.2.0", FullSourceIp = "192.0.2.77" }, Cancel);
        var failedNew = await store.AppendAsync(Draft(450, AuditTrail.Basic, AuditEventTypes.SignInFailed) with { SourceIp = "192.0.2.0", FullSourceIp = "192.0.2.78" }, Cancel);

        // Act
        var summary = await store.PurgeAsync(new AuditPurgeCutoffs(100, 200, 300, 400), 1_000, Cancel);
        var remaining = await ReadAllAsync(store);
        var anchors = (await store.ReadAnchorsAsync(Cancel)).Where(anchor => anchor.AfterSeq >= basicOld.Seq).ToArray();

        // Assert
        summary.Should().Be(new AuditPurgeSummary(3, 1, 50, 250));
        remaining.Select(entry => entry.Seq).Should().Equal(basicNew.Seq, extendedNew.Seq, downloadNew.Seq, failedOld.Seq, failedNew.Seq);
        anchors.Select(anchor => anchor.AfterSeq).Should().Equal(basicOld.Seq, extendedOld.Seq, downloadOld.Seq);
        anchors.Should().OnlyContain(anchor => anchor.PurgedCount == 1 && anchor.CreatedAtMs == 1_000);
        remaining.Single(entry => entry.Seq == failedOld.Seq).Should().Match<AuditEntry>(
            entry => entry.Draft.SourceIp == "192.0.2.0" && entry.Draft.FullSourceIp == null && !entry.Redacted && AuditChain.HashMatches(entry));
        remaining.Single(entry => entry.Seq == failedNew.Seq).Draft.FullSourceIp.Should().Be("192.0.2.78");
        (await VerifyAsync(store)).Should().BeEmpty();
    }

    /// <summary>Verifies that a purge of everything leaves the chain head in an anchor, so the next append continues the numbers and the chain.</summary>
    [Fact]
    public async Task AppendAsync_AfterEverythingWasPurged_ContinuesFromTheAnchor()
    {
        // Arrange
        var store = await GetAsync<IAuditStore>();
        await ClearAsync(store);
        var last = await store.AppendAsync(NewDraft(1), Cancel);

        // Act
        await store.PurgeAsync(_everything, 5, Cancel);
        var next = await store.AppendAsync(NewDraft(2), Cancel);

        // Assert
        next.Seq.Should().Be(last.Seq + 1);
        next.PrevHash.Should().Equal(last.EntryHash);
        (await VerifyAsync(store)).Should().BeEmpty();
    }

    /// <summary>
    /// Verifies the head a checkpoint signs: the newest entry with the number of redacted entries, and after a purge of
    /// everything the anchor that holds the head.
    /// </summary>
    [Fact]
    public async Task ReadHeadAsync_EntriesThenPurge_ReturnsNewestEntryThenAnchor()
    {
        // Arrange
        var store = await GetAsync<IAuditStore>();
        await ClearAsync(store);
        await store.AppendAsync(NewDraft(1), Cancel);
        var last = await store.AppendAsync(NewDraft(2), Cancel);
        await using (var connection = await OpenConnectionAsync())
        {
            await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_maintenance SET active = (1 = 1)");
            await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_entries SET redacted = (1 = 1) WHERE seq = @Seq", new { last.Seq });
            await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_maintenance SET active = (1 = 0)");
        }

        // Act
        var head = await store.ReadHeadAsync(Cancel);
        await store.PurgeAsync(_everything, 3, Cancel);
        var afterPurge = await store.ReadHeadAsync(Cancel);

        // Assert
        head.Should().BeEquivalentTo(new AuditHead(last.Seq, last.EntryHash, 1));
        afterPurge.Should().BeEquivalentTo(new AuditHead(last.Seq, last.EntryHash, 0));
    }

    /// <summary>Verifies that the check used here notices a changed field, so a passing chain means something.</summary>
    [Fact]
    public async Task VerifyAsync_ChangedRow_IsReported()
    {
        // Arrange
        var store = await GetAsync<IAuditStore>();
        await ClearAsync(store);
        var first = await store.AppendAsync(NewDraft(1), Cancel);
        await store.AppendAsync(NewDraft(2), Cancel);
        await using (var connection = await OpenConnectionAsync())
        {
            // As someone with the table owner's rights could, past the trigger (AUD-01b): the chain is the check that remains.
            await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_maintenance SET active = (1 = 1)");
            await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_entries SET reason_code = 'forged' WHERE seq = @Seq", new { first.Seq });
            await Dapper.SqlMapper.ExecuteAsync(connection, "UPDATE audit_maintenance SET active = (1 = 0)");
        }

        // Act
        var problems = await VerifyAsync(store);

        // Assert
        problems.Should().Equal(first.Seq);
    }

    /// <summary>
    /// Verifies the table protection (AUD-01b): an UPDATE or DELETE of an entry outside the retention job fails, also right
    /// after a purge (the flag is off again), while the purge itself still deletes and the chain verifies from its anchor.
    /// </summary>
    /// <param name="statement">The direct change that must fail.</param>
    [Theory]
    [InlineData("UPDATE audit_entries SET reason_code = 'forged'")]
    [InlineData("DELETE FROM audit_entries")]
    public async Task DirectChange_OutsideTheRetentionJob_FailsAndLeavesTheEntries(string statement)
    {
        // Arrange
        var store = await GetAsync<IAuditStore>();
        await ClearAsync(store);
        await store.AppendAsync(NewDraft(1), Cancel);
        await store.PurgeAsync(new AuditPurgeCutoffs(0, 0, 0, 0), 2, Cancel);
        await store.AppendAsync(NewDraft(2), Cancel);
        await using var connection = await OpenConnectionAsync();

        // Act
        var act = () => Dapper.SqlMapper.ExecuteAsync(connection, statement);

        // Assert
        (await act.Should().ThrowAsync<System.Data.Common.DbException>()).Which.Message.Should().Contain("append-only");
        (await ReadAllAsync(store)).Should().HaveCount(2).And.OnlyContain(entry => entry.Draft.ReasonCode == null);
        (await store.PurgeAsync(_everything, 3, Cancel)).Deleted.Should().Be(2);
        (await ReadAllAsync(store)).Should().BeEmpty();
        (await VerifyAsync(store)).Should().BeEmpty();
        await store.AppendAsync(NewDraft(3), Cancel);
        await act.Should().ThrowAsync<System.Data.Common.DbException>("the flag is off again after the purge");
    }

    private static AuditEntryDraft NewDraft(int number) => Draft(1_000 + number, AuditTrail.Basic, AuditEventTypes.SettingChanged);

    private static AuditEntryDraft Draft(long occurredAtMs, AuditTrail trail, string eventType) => new(
        Guid.CreateVersion7(), occurredAtMs, trail, eventType, AuditResult.Success, null, AuditActorKind.Admin, null, null, null, null,
        null, null, Guid.CreateVersion7(), "{}", "test");

    private static async Task ClearAsync(IAuditStore store) => await store.PurgeAsync(_everything, 1, Cancel);

    private static async Task<List<AuditEntry>> ReadAllAsync(IAuditStore store)
    {
        var all = new List<AuditEntry>();
        while (true)
        {
            var page = await store.ReadPageAsync(all.Count == 0 ? 0 : all[^1].Seq, 20, Cancel);
            if (page.Count == 0)
            {
                return all;
            }

            all.AddRange(page);
        }
    }

    // The rule AUD-02's verifier will have: a hash matches its content (unless redacted), and each entry links to the one before
    // it, or to the anchor of the run that was purged between them. Returns the sequence numbers that fail.
    private static async Task<List<long>> VerifyAsync(IAuditStore store)
    {
        var anchors = (await store.ReadAnchorsAsync(Cancel)).ToDictionary(anchor => anchor.AfterSeq);
        var problems = new List<long>();
        AuditEntry? previous = null;
        foreach (var entry in await ReadAllAsync(store))
        {
            var linked = previous is not null && entry.Seq == previous.Seq + 1
                ? entry.PrevHash.SequenceEqual(previous.EntryHash)
                : anchors.TryGetValue(entry.Seq - 1, out var anchor)
                    ? entry.PrevHash.SequenceEqual(anchor.PurgedHash)
                    : entry.Seq == 1 && entry.PrevHash.SequenceEqual(AuditChain.GenesisHash);
            if (!linked || !AuditChain.HashMatches(entry))
            {
                problems.Add(entry.Seq);
            }

            previous = entry;
        }

        return problems;
    }
}
