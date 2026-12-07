// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Tests;

/// <summary>The checks of a server's registrations on several relays (SMRS-05).</summary>
public sealed class RelayServerSetTests
{
    private sealed class NoSessions : IRelayServerSessions
    {
        public ValueTask OnSessionOpenAsync(SessionOpen open, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask OnOfferAsync(SignalOffer offer, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask OnCandidatesAsync(SignalCandidates candidates, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask OnPunchStartAsync(PunchStart start, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask OnSessionClosedAsync(SessionClose close, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    private static RelayServerSettings Relay(string name, Guid serverId) => new(new Uri($"wss://{name}.example.org/relay"), $"{name}.example.org", serverId);

    /// <summary>One connection per relay, in the order given, one session handler for each, and an honest status before anything connected.</summary>
    [Fact]
    public async Task Create_TwoRelays_OneConnectionEachInOrder()
    {
        // Arrange
        using var key = Key.Create(SignatureAlgorithm.Ed25519);
        var serverId = Guid.CreateVersion7();
        var asked = new List<int>();

        // Act
        await using var set = new RelayServerSet([Relay("one", serverId), Relay("two", serverId)], key, index =>
        {
            asked.Add(index);
            return new NoSessions();
        });

        // Assert
        set.Connections.Should().HaveCount(2);
        asked.Should().Equal(0, 1);
        set.RegisteredCount.Should().Be(0);
        set.GetStatus().Select(status => (status.RelayId, status.IsRegistered)).Should().Equal(("one.example.org", false), ("two.example.org", false));
    }

    /// <summary>A list that is empty, too long, mixes server IDs or repeats a relay is a programming error.</summary>
    [Fact]
    public void Create_InvalidLists_Throw()
    {
        // Arrange
        using var key = Key.Create(SignatureAlgorithm.Ed25519);
        var id = Guid.CreateVersion7();
        var tooMany = Enumerable.Range(0, RelayFailoverOptions.MaxRelays + 1).Select(i => Relay($"r{i}", id)).ToArray();

        // Act / Assert
        var empty = () => new RelayServerSet([], key, _ => new NoSessions());
        var many = () => new RelayServerSet(tooMany, key, _ => new NoSessions());
        var mixed = () => new RelayServerSet([Relay("one", id), Relay("two", Guid.CreateVersion7())], key, _ => new NoSessions());
        var repeated = () => new RelayServerSet([Relay("one", id), Relay("one", id)], key, _ => new NoSessions());
        empty.Should().Throw<ArgumentException>();
        many.Should().Throw<ArgumentException>();
        mixed.Should().Throw<ArgumentException>();
        repeated.Should().Throw<ArgumentException>();
    }
}
