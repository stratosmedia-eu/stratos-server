// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using NSubstitute;
using Stratos.Core.Audit;
using Stratos.Core.Ids;

namespace Stratos.Core.Tests.Audit;

/// <summary>
/// Tests of the audit verifier (AUD-02, 02.4) and the owner's redaction rules R2–R4 on an in-memory trail: every kind of tampering
/// is found at the right sequence number, while truncated addresses, recorded erasures and purged prefixes still verify.
/// </summary>
public sealed class AuditVerifierTests
{
    private readonly MemoryTrail _trail = new();
    private readonly TestSigner _signer = new(Guid.CreateVersion7());

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that an untouched chain with its checkpoints verifies, and that the counts are reported.</summary>
    [Fact]
    public async Task VerifyAsync_UntouchedChain_IsIntact()
    {
        // Arrange
        _trail.AppendMany(5);
        await CheckpointAsync();
        _trail.AppendMany(3);
        await CheckpointAsync();

        // Act
        var result = await VerifyAsync();

        // Assert
        result.Should().BeEquivalentTo(new AuditVerification(true, null, null, 8, 8, 2, 0, []));
    }

    /// <summary>Verifies that a changed field is found at its entry.</summary>
    [Fact]
    public async Task VerifyAsync_ChangedField_ReportsThatSeq()
    {
        // Arrange
        _trail.AppendMany(5);
        _trail.Replace(3, entry => entry with { Draft = entry.Draft with { ReasonCode = "forged" } });

        // Act
        var result = await VerifyAsync();

        // Assert
        Broken(result, 3, AuditBreakReason.EntryChanged);
    }

    /// <summary>Verifies that a deleted middle entry is found as the first missing sequence number.</summary>
    [Fact]
    public async Task VerifyAsync_DeletedMiddleEntry_ReportsTheMissingSeq()
    {
        // Arrange
        _trail.AppendMany(5);
        _trail.Entries.RemoveAll(entry => entry.Seq == 3);

        // Act
        var result = await VerifyAsync();

        // Assert
        Broken(result, 3, AuditBreakReason.EntriesMissing);
    }

    /// <summary>Verifies that two entries swapped in order fail at the first one out of place.</summary>
    [Fact]
    public async Task VerifyAsync_SwappedOrder_ReportsTheFirstOutOfPlace()
    {
        // Arrange
        _trail.AppendMany(5);
        var third = _trail.Entries[2];
        var fourth = _trail.Entries[3];
        _trail.Entries[2] = fourth with { Seq = 3 };
        _trail.Entries[3] = third with { Seq = 4 };

        // Act
        var result = await VerifyAsync();

        // Assert
        Broken(result, 3, AuditBreakReason.LinkBroken);
    }

    /// <summary>Verifies that a checkpoint signed with another key fails, and so does one that names another server.</summary>
    [Fact]
    public async Task VerifyAsync_ForgedCheckpoint_ReportsItsSeq()
    {
        // Arrange
        _trail.AppendMany(4);
        var head = await _trail.ReadHeadAsync(Cancel) ?? throw new InvalidOperationException("The trail has entries.");
        _trail.Checkpoints.Add(AuditCheckpoints.Sign(Guid.CreateVersion7(), head, 10, new TestSigner(_signer.ServerId)));
        var foreign = AuditCheckpoints.Sign(Guid.CreateVersion7(), head, 10, new TestSigner(Guid.CreateVersion7()));

        // Act
        var wrongKey = await VerifyAsync();
        _trail.Checkpoints.Clear();
        var otherServer = await VerifyAsync(foreign);

        // Assert
        Broken(wrongKey, 4, AuditBreakReason.CheckpointSignatureInvalid);
        Broken(otherServer, 4, AuditBreakReason.CheckpointSignatureInvalid);
    }

    /// <summary>
    /// Verifies that a chain rewritten consistently from some entry on (every hash recomputed, as someone with the database could)
    /// still fails at a checkpoint that signed the old head.
    /// </summary>
    [Fact]
    public async Task VerifyAsync_RewrittenChainAfterCheckpoint_ReportsTheCheckpoint()
    {
        // Arrange
        _trail.AppendMany(6);
        await CheckpointAsync();
        _trail.Rewrite(fromSeq: 4, entry => entry.Draft with { ReasonCode = "rewritten" });

        // Act
        var result = await VerifyAsync();

        // Assert
        Broken(result, 6, AuditBreakReason.CheckpointMismatch);
    }

    /// <summary>
    /// Verifies that a cut tail goes unnoticed when the internal checkpoints were removed too, and is found with a checkpoint
    /// file kept off the server (AUDIT-R1 §3.2).
    /// </summary>
    [Fact]
    public async Task VerifyAsync_TruncatedTail_FoundOnlyWithExternalCheckpoint()
    {
        // Arrange
        _trail.AppendMany(8);
        var external = AuditCheckpoints.FromFile(AuditCheckpoints.ToFile(await CheckpointAsync())).Value;
        _trail.Entries.RemoveAll(entry => entry.Seq > 5);
        _trail.Checkpoints.Clear();

        // Act
        var without = await VerifyAsync();
        var with = await VerifyAsync(external);

        // Assert
        without.Intact.Should().BeTrue("nothing inside the server remembers the cut entries");
        Broken(with, 6, AuditBreakReason.TailMissing);
    }

    /// <summary>
    /// Verifies rule R2: a failed sign-in's truncated address is part of the hash, the full one is not, so clearing the full
    /// address (the 30-day retention) leaves the entry unredacted and verifiable, while changing the truncated one is found.
    /// </summary>
    [Fact]
    public async Task VerifyAsync_FullAddressCleared_StaysIntactButTruncatedAddressIsHashed()
    {
        // Arrange
        _trail.Append(Draft(AuditEventTypes.SignInFailed) with { SourceIp = "192.0.2.0", FullSourceIp = "192.0.2.77" });
        _trail.AppendMany(2);
        await CheckpointAsync();

        // Act
        _trail.Replace(1, entry => entry with { Draft = entry.Draft with { FullSourceIp = null } });
        var cleared = await VerifyAsync();
        _trail.Replace(1, entry => entry with { Draft = entry.Draft with { SourceIp = "198.51.100.0" } });
        var changed = await VerifyAsync();

        // Assert
        cleared.Intact.Should().BeTrue();
        cleared.RedactedCount.Should().Be(0);
        Broken(changed, 1, AuditBreakReason.EntryChanged);
    }

    /// <summary>Verifies rule R3: a redaction flag set by hand, without its record, fails instead of skipping the hash check.</summary>
    [Fact]
    public async Task VerifyAsync_RedactedFlagWithoutRecord_ReportsRedactionUnrecorded()
    {
        // Arrange
        _trail.AppendMany(4);
        _trail.Replace(2, entry => entry with { Redacted = true, Draft = entry.Draft with { ReasonCode = "forged" } });

        // Act
        var result = await VerifyAsync();

        // Assert
        Broken(result, 2, AuditBreakReason.RedactionUnrecorded);
    }

    /// <summary>
    /// Verifies rules R3 and R4: an erased entry with its <c>audit.redacted</c> record verifies, keeps its stored hash, and raises an
    /// alarm at the checkpoint signed before the erasure; changing the entry again after the erasure is found.
    /// </summary>
    [Fact]
    public async Task VerifyAsync_RecordedErasure_IsIntactWithAlarmUntilChangedAgain()
    {
        // Arrange
        var person = Guid.CreateVersion7();
        _trail.Append(Draft(AuditEventTypes.SignInSucceeded) with { ActorId = person, SourceIp = "192.0.2.0" });
        _trail.AppendMany(3);
        await CheckpointAsync();
        _trail.Erase(1, entry => entry.Draft with { ActorId = Guid.CreateVersion7(), SourceIp = null });
        await CheckpointAsync();

        // Act
        var erased = await VerifyAsync();
        _trail.Replace(1, entry => entry with { Draft = entry.Draft with { ReasonCode = "later" } });
        var changedAgain = await VerifyAsync();

        // Assert
        erased.Intact.Should().BeTrue();
        erased.RedactedCount.Should().Be(1);
        erased.Alarms.Should().Equal(new AuditRedactionAlarm(4, 0, 1));
        _trail.Entries[0].EntryHash.Should().Equal(_trail.Original(1).EntryHash, "the erasure keeps the stored hash");
        Broken(changedAgain, 1, AuditBreakReason.RedactionMismatch);
    }

    /// <summary>
    /// Verifies that a purged prefix verifies from its anchors, also across two purges, and that an anchor whose count does not
    /// account for the gap is found.
    /// </summary>
    [Fact]
    public async Task VerifyAsync_PurgedPrefix_VerifiesFromAnchorsButNotAWrongCount()
    {
        // Arrange
        _trail.AppendMany(10);
        await CheckpointAsync();
        _trail.Purge(1, 3);
        _trail.Purge(4, 6);

        // Act
        var purged = await VerifyAsync();
        var anchor = _trail.Anchors[^1];
        _trail.Anchors[^1] = anchor with { PurgedCount = 2 };
        var wrongCount = await VerifyAsync();

        // Assert
        purged.Intact.Should().BeTrue();
        purged.EntriesChecked.Should().Be(4);
        Broken(wrongCount, 1, AuditBreakReason.EntriesMissing);
    }

    /// <summary>
    /// Verifies AUD-02c.1: someone with the database deletes the entries up to a checkpoint's head and hides the cut behind an
    /// anchor with the signed head hash. An anchor that early cannot come from a real purge, so the checkpoint breaks.
    /// </summary>
    [Fact]
    public async Task VerifyAsync_ForgedAnchorSoonAfterCheckpoint_ReportsAnchorTooEarly()
    {
        // Arrange
        _trail.AppendMany(8);
        var checkpoint = await CheckpointAsync();
        var tooEarly = checkpoint.OccurredAtMs + (long)AuditRetentionPolicy.ShortestRetention.TotalMilliseconds - 1;
        _trail.Purge(4, 8, tooEarly);

        // Act
        var verification = await VerifyAsync();

        // Assert
        Broken(verification, 8, AuditBreakReason.AnchorTooEarly);
    }

    /// <summary>Verifies that a real purge of a checkpoint's entry, at least the shortest retention after the checkpoint, still verifies.</summary>
    [Fact]
    public async Task VerifyAsync_PurgeOfCheckpointEntryAfterShortestRetention_IsIntact()
    {
        // Arrange
        _trail.AppendMany(8);
        var checkpoint = await CheckpointAsync();
        _trail.Purge(1, 8, checkpoint.OccurredAtMs + (long)AuditRetentionPolicy.ShortestRetention.TotalMilliseconds);
        _trail.AppendMany(1);

        // Act
        var verification = await VerifyAsync();

        // Assert
        verification.Intact.Should().BeTrue();
    }

    /// <summary>Verifies that the shortest retention is the lowest bound of the kinds a purge deletes, and that a lower setting is refused.</summary>
    [Fact]
    public void ShortestRetention_IsTheLowestDeletingBound()
    {
        // Act
        var tooShort = AuditRetentionPolicy.Create(AuditRetentionPolicy.MinBasicDays, 14, AuditRetentionPolicy.MinExtendedDays - 1, AuditRetentionPolicy.MinDownloadsDays);

        // Assert
        AuditRetentionPolicy.ShortestRetention.Should().Be(TimeSpan.FromDays(7));
        tooShort.IsFailure.Should().BeTrue();
    }

    /// <summary>Verifies that a checkpoint in an unknown form is refused, not passed.</summary>
    [Fact]
    public async Task VerifyAsync_UnknownCheckpointVersion_ReturnsError()
    {
        // Arrange
        _trail.AppendMany(2);
        var checkpoint = await CheckpointAsync() with { SchemaVersion = 99 };

        // Act
        var result = await new AuditVerifier(_trail, _trail, _signer).VerifyAsync(checkpoint, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("audit.checkpointVersionUnknown");
    }

    /// <summary>Verifies that a checkpoint file round-trips, and that text that is not one is refused.</summary>
    /// <param name="text">The text that is not a checkpoint file.</param>
    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("""{"seq":1,"headHash":"zz","alg":"EdDSA","kid":"a","signature":"AA=="}""")]
    public async Task FromFile_RoundTripAndGarbage_ReadsOrRefuses(string text)
    {
        // Arrange
        _trail.AppendMany(1);
        var checkpoint = await CheckpointAsync();

        // Act
        var read = AuditCheckpoints.FromFile(AuditCheckpoints.ToFile(checkpoint));
        var garbage = AuditCheckpoints.FromFile(text);

        // Assert
        read.Value.Should().BeEquivalentTo(checkpoint);
        garbage.Error.Should().Be(AuditErrors.CheckpointFileInvalid);
    }

    /// <summary>Verifies the checkpoint cadence: due after an hour or a thousand entries, never twice for the same head.</summary>
    [Fact]
    public async Task WriteIfDueAsync_Cadence_SignsOnlyWhenDue()
    {
        // Arrange
        var time = new FixedTimeProvider(DateTimeOffset.UnixEpoch.AddDays(1));
        var writer = Writer(time);
        _trail.AppendMany(2);

        // Act
        var first = await writer.WriteIfDueAsync(Cancel);
        var sameHead = await writer.WriteAsync(Cancel);
        _trail.AppendMany(1);
        var tooSoon = await writer.WriteIfDueAsync(Cancel);
        time.UtcNow += AuditCheckpointWriter.Every;
        var afterAnHour = await writer.WriteIfDueAsync(Cancel);
        _trail.AppendMany(AuditCheckpointWriter.EveryEntries);
        var afterManyEntries = await writer.WriteIfDueAsync(Cancel);

        // Assert
        first.Should().Match<AuditCheckpoint>(checkpoint => checkpoint.Seq == 2);
        sameHead.Should().BeNull();
        tooSoon.Should().BeNull();
        afterAnHour.Should().Match<AuditCheckpoint>(checkpoint => checkpoint.Seq == 3);
        afterManyEntries.Should().Match<AuditCheckpoint>(checkpoint => checkpoint.Seq == 3 + AuditCheckpointWriter.EveryEntries);
        _trail.Checkpoints.Should().OnlyContain(checkpoint => checkpoint.KeyId == _signer.KeyId && checkpoint.ServerId == _signer.ServerId);
    }

    /// <summary>Verifies rule R2 in the writer: the hashed address is truncated, the full one is kept only for a failed sign-in.</summary>
    /// <param name="eventType">The event.</param>
    /// <param name="keepsFull">Whether the full address is kept.</param>
    [Theory]
    [InlineData(AuditEventTypes.SignInFailed, true)]
    [InlineData(AuditEventTypes.SignInSucceeded, false)]
    public async Task WriteAsync_FullSourceIp_TruncatesAndKeepsFullOnlyForFailedSignIn(string eventType, bool keepsFull)
    {
        // Arrange
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(_ => Guid.CreateVersion7());
        var writer = new AuditWriter(_trail, ids, TimeProvider.System, Substitute.For<IAuditFailureLog>());

        // Act
        await writer.WriteAsync(AuditTrail.Basic, eventType, AuditResult.Failure, AuditActorKind.Anonymous, new AuditWriteOptions { FullSourceIp = "2001:db8:1:2::77" }, Cancel);

        // Assert
        var draft = _trail.Entries.Single().Draft;
        draft.SourceIp.Should().Be("2001:db8:1::");
        draft.FullSourceIp.Should().Be(keepsFull ? "2001:db8:1:2::77" : null);
    }

    private static AuditEntryDraft Draft(string eventType) => new(
        Guid.CreateVersion7(), 1_000, AuditTrail.Basic, eventType, AuditResult.Success, null, AuditActorKind.Admin, null, null, null, null,
        null, null, Guid.CreateVersion7(), "{}", "test");

    private static void Broken(AuditVerification verification, long seq, AuditBreakReason reason)
    {
        verification.Intact.Should().BeFalse();
        verification.FirstBrokenSeq.Should().Be(seq);
        verification.Reason.Should().Be(reason);
    }

    private AuditCheckpointWriter Writer(TimeProvider? time = null)
    {
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(_ => Guid.CreateVersion7());
        return new AuditCheckpointWriter(_trail, _trail, _signer, ids, time ?? new FixedTimeProvider(DateTimeOffset.UnixEpoch.AddDays(1)));
    }

    private async Task<AuditCheckpoint> CheckpointAsync() =>
        await Writer().WriteAsync(Cancel) ?? throw new InvalidOperationException("The head did not move since the last checkpoint.");

    private async Task<AuditVerification> VerifyAsync(AuditCheckpoint? external = null)
    {
        var result = await new AuditVerifier(_trail, _trail, _signer).VerifyAsync(external, Cancel);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    /// <summary>The trail in memory, with the hash rule of the real stores; the tests change it as someone with the database could.</summary>
    private sealed class MemoryTrail : IAuditStore, IAuditCheckpointStore
    {
        private readonly Dictionary<long, AuditEntry> _originals = [];

        public List<AuditEntry> Entries { get; } = [];

        public List<AuditAnchor> Anchors { get; } = [];

        public List<AuditCheckpoint> Checkpoints { get; } = [];

        public AuditEntry Original(long seq) => _originals[seq];

        public AuditEntry Append(AuditEntryDraft draft)
        {
            var (seq, prev) = Head();
            var entry = new AuditEntry(seq + 1, draft, prev, AuditChain.ComputeHash(seq + 1, draft, prev), false, AuditChain.SchemaVersion);
            Entries.Add(entry);
            _originals[entry.Seq] = entry;
            return entry;
        }

        public void AppendMany(int count)
        {
            for (var i = 0; i < count; i++)
            {
                Append(Draft(AuditEventTypes.SettingChanged));
            }
        }

        public void Replace(long seq, Func<AuditEntry, AuditEntry> change)
        {
            var index = Entries.FindIndex(entry => entry.Seq == seq);
            Entries[index] = change(Entries[index]);
        }

        // Recomputes every hash from an entry on, keeping the chain consistent in itself.
        public void Rewrite(long fromSeq, Func<AuditEntry, AuditEntryDraft> change)
        {
            for (var index = Entries.FindIndex(entry => entry.Seq == fromSeq); index < Entries.Count; index++)
            {
                var entry = Entries[index];
                var prev = Entries[index - 1].EntryHash;
                var draft = change(entry);
                Entries[index] = entry with { Draft = draft, PrevHash = prev, EntryHash = AuditChain.ComputeHash(entry.Seq, draft, prev) };
            }
        }

        // What the erasure (AUD-06) does: rewrite the fields, keep the hash, set the flag, and record it in the chain.
        public void Erase(long seq, Func<AuditEntry, AuditEntryDraft> change)
        {
            var before = Entries.Single(entry => entry.Seq == seq);
            var after = before with { Draft = change(before), Redacted = true };
            Replace(seq, _ => after);
            Append(Draft(AuditEventTypes.Redacted) with { DetailsJson = AuditRedaction.Details(before, after, AuditRedaction.Erasure) });
        }

        public void Purge(long fromSeq, long toSeq, long createdAtMs = 1)
        {
            var last = Entries.Single(entry => entry.Seq == toSeq);
            Entries.RemoveAll(entry => entry.Seq >= fromSeq && entry.Seq <= toSeq);
            Anchors.Add(new AuditAnchor(toSeq, last.EntryHash, (int)(toSeq - fromSeq + 1), createdAtMs));
        }

        public Task<AuditEntry> AppendAsync(AuditEntryDraft draft, CancellationToken cancellationToken = default) => Task.FromResult(Append(draft));

        public Task<IReadOnlyList<AuditEntry>> ReadPageAsync(long afterSeq, int limit, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>([.. Entries.Where(entry => entry.Seq > afterSeq).OrderBy(entry => entry.Seq).Take(limit)]);

        public Task<IReadOnlyList<AuditEntry>> ReadRangeAsync(long fromSeq, long toSeq, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>([.. Entries.Where(entry => entry.Seq >= fromSeq && entry.Seq <= toSeq)]);

        public Task<IReadOnlyList<AuditAnchor>> ReadAnchorsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditAnchor>>([.. Anchors]);

        public Task<AuditHead?> ReadHeadAsync(CancellationToken cancellationToken = default)
        {
            var (seq, hash) = Head();
            return Task.FromResult(seq == 0 ? null : new AuditHead(seq, hash, Entries.Count(entry => entry.Redacted && entry.Seq <= seq)));
        }

        public Task<AuditPurgeSummary> PurgeAsync(AuditPurgeCutoffs cutoffs, long nowMs, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The tests purge with Purge(from, to).");

        public Task<bool> AddAsync(AuditCheckpoint checkpoint, CancellationToken cancellationToken = default)
        {
            if (Checkpoints.Exists(existing => existing.Seq == checkpoint.Seq))
            {
                return Task.FromResult(false);
            }

            Checkpoints.Add(checkpoint);
            return Task.FromResult(true);
        }

        public Task<AuditCheckpoint?> ReadLatestAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Checkpoints.MaxBy(checkpoint => checkpoint.Seq));

        public Task<IReadOnlyList<AuditCheckpoint>> ReadAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditCheckpoint>>([.. Checkpoints.OrderBy(checkpoint => checkpoint.Seq)]);

        private (long Seq, byte[] Hash) Head()
        {
            var entry = Entries.Count == 0 ? null : Entries[^1];
            var anchor = Anchors.Count == 0 ? null : Anchors.MaxBy(each => each.AfterSeq);
            return entry is not null && (anchor is null || entry.Seq > anchor.AfterSeq) ? (entry.Seq, entry.EntryHash)
                : anchor is not null ? (anchor.AfterSeq, anchor.PurgedHash)
                : (0, AuditChain.GenesisHash);
        }
    }

    /// <summary>HMAC with a random key per instance: a second instance is another key. The Ed25519 signer is tested in the host.</summary>
    private sealed class TestSigner(Guid serverId) : IAuditSigner
    {
        private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

        public Guid ServerId => serverId;

        public string Algorithm => "HS256";

        public string KeyId => Convert.ToHexStringLower(SHA256.HashData(_key))[..16];

        public byte[] Sign(ReadOnlySpan<byte> data) => HMACSHA256.HashData(_key, data);

        public bool Verify(string algorithm, string keyId, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) =>
            algorithm == Algorithm && keyId == KeyId && CryptographicOperations.FixedTimeEquals(Sign(data), signature);
    }
}
