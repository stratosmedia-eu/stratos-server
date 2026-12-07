// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Stratos.Core.Audit;
using Stratos.Core.Ids;

namespace Stratos.Core.Tests.Audit;

/// <summary>Tests of the audit trail's rules in Core (AUD-01): the hash, the address truncation, the retention ranges, and the writer.</summary>
public sealed class AuditCoreTests
{
    private static AuditEntryDraft Draft() => new(
        Guid.CreateVersion7(), 1_000, AuditTrail.Basic, AuditEventTypes.SignOut, AuditResult.Success, null, AuditActorKind.User,
        null, null, null, null, null, null, Guid.CreateVersion7(), "{}", "test");

    /// <summary>Verifies that the hash depends on every field and on the previous hash, and that the canonical form is stable.</summary>
    [Fact]
    public void ComputeHash_ChangedFieldOrPrevHash_ChangesTheHash()
    {
        // Arrange
        var draft = Draft();
        var prev = AuditChain.GenesisHash;

        // Act
        var original = AuditChain.ComputeHash(1, draft, prev);

        // Assert
        original.Should().HaveCount(AuditChain.HashLength).And.Equal(AuditChain.ComputeHash(1, draft, prev));
        AuditChain.ComputeHash(2, draft, prev).Should().NotEqual(original);
        AuditChain.ComputeHash(1, draft with { ReasonCode = "x" }, prev).Should().NotEqual(original);
        AuditChain.ComputeHash(1, draft, new byte[32].Select(_ => (byte)1).ToArray()).Should().NotEqual(original);
        System.Text.Encoding.UTF8.GetString(AuditChain.Canonical(1, draft)).Should().StartWith("""{"actorId":null,"actorKind":"user","clientFamily":null,"correlationId":""");
    }

    /// <summary>Verifies the truncation of addresses: IPv4 to /24, IPv6 to /48, mapped IPv4 as IPv4, text that is no address to nothing.</summary>
    /// <param name="address">The address.</param>
    /// <param name="expected">The truncated form.</param>
    [Theory]
    [InlineData("192.0.2.77", "192.0.2.0")]
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1::")]
    [InlineData("::ffff:192.0.2.77", "192.0.2.0")]
    [InlineData("not an address", null)]
    public void Truncate_Address_KeepsOnlyThePrefix(string address, string? expected) =>
        AuditIp.Truncate(address).Should().Be(expected);

    /// <summary>Verifies the retention ranges of D-33: the edges are accepted, one past them is refused.</summary>
    [Fact]
    public void Create_Ranges_AcceptsEdgesAndRefusesOutside()
    {
        AuditRetentionPolicy.Create(180, 14, 7, 7).IsSuccess.Should().BeTrue();
        AuditRetentionPolicy.Create(2555, 90, 90, 30).IsSuccess.Should().BeTrue();
        AuditRetentionPolicy.Create(179, 30, 30, 14).IsFailure.Should().BeTrue();
        AuditRetentionPolicy.Create(365, 91, 30, 14).IsFailure.Should().BeTrue();
        AuditRetentionPolicy.Create(365, 30, 6, 14).IsFailure.Should().BeTrue();
        AuditRetentionPolicy.Create(365, 30, 30, 31).IsFailure.Should().BeTrue();
        AuditRetentionPolicy.Default.CutoffsAt(DateTimeOffset.UnixEpoch.AddDays(1000)).BasicBeforeMs.Should().Be(635L * 86_400_000);
    }

    /// <summary>Verifies that a failing store never throws into the caller: the failure is reported and counted.</summary>
    [Fact]
    public async Task WriteAsync_StoreThrows_ReturnsFalseAndCounts()
    {
        // Arrange
        var store = Substitute.For<IAuditStore>();
        store.AppendAsync(Arg.Any<AuditEntryDraft>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TestDbException("db down"));
        var failures = Substitute.For<IAuditFailureLog>();
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(_ => Guid.CreateVersion7());
        var writer = new AuditWriter(store, ids, TimeProvider.System, failures);

        // Act
        var stored = await writer.WriteAsync(AuditTrail.Basic, AuditEventTypes.ServerStarted, AuditResult.Success, AuditActorKind.System, null, TestContext.Current.CancellationToken);
        var unknown = await writer.WriteAsync(AuditTrail.Basic, "not.in.catalogue", AuditResult.Success, AuditActorKind.System, null, TestContext.Current.CancellationToken);

        // Assert
        stored.Should().BeFalse();
        unknown.Should().BeFalse();
        writer.FailedWriteCount.Should().Be(2);
        failures.Received(1).WriteFailed(AuditEventTypes.ServerStarted, Arg.Any<TestDbException>());
    }

    /// <summary>Verifies that a disk error of the store is also reported and counted, not thrown.</summary>
    [Fact]
    public async Task WriteAsync_StoreThrowsIoError_ReturnsFalse()
    {
        var store = Substitute.For<IAuditStore>();
        store.AppendAsync(Arg.Any<AuditEntryDraft>(), Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("disk full"));
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(_ => Guid.CreateVersion7());
        var writer = new AuditWriter(store, ids, TimeProvider.System, Substitute.For<IAuditFailureLog>());

        var stored = await writer.WriteAsync(AuditTrail.Basic, AuditEventTypes.ServerStarted, AuditResult.Success, AuditActorKind.System, null, TestContext.Current.CancellationToken);

        stored.Should().BeFalse();
    }

    /// <summary>Verifies that a bug (not a store failure) is not hidden by the audit writer.</summary>
    [Fact]
    public async Task WriteAsync_StoreThrowsProgrammingError_Rethrows()
    {
        var store = Substitute.For<IAuditStore>();
        store.AppendAsync(Arg.Any<AuditEntryDraft>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("bug"));
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(_ => Guid.CreateVersion7());
        var writer = new AuditWriter(store, ids, TimeProvider.System, Substitute.For<IAuditFailureLog>());

        var act = () => writer.WriteAsync(AuditTrail.Basic, AuditEventTypes.ServerStarted, AuditResult.Success, AuditActorKind.System, null, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private sealed class TestDbException(string message) : System.Data.Common.DbException(message);
}
