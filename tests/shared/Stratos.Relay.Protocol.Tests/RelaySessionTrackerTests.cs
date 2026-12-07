// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tests;

/// <summary>
/// Tests what a server remembers of the sessions its relay opened (audit A7, M1): the relay is not trusted, so a message
/// for an unknown session, out of order, or past a limit is not accepted.
/// </summary>
public sealed class RelaySessionTrackerTests
{
    private const string Client = "client-a";
    private readonly ManualTimeProvider _clock = new();

    /// <summary>Verifies that an offer, candidates and a start signal for a session that was never opened are refused.</summary>
    [Fact]
    public void Messages_UnknownSession_AreRefused()
    {
        // Arrange
        var tracker = new RelaySessionTracker(_clock);
        var id = RelaySessionIds.Create();

        // Act and assert
        tracker.TryOffer(id).Should().BeFalse();
        tracker.TryCandidates(id).Should().BeFalse();
        tracker.TryAnswered(id).Should().BeFalse();
        tracker.TryPunchStart(id).Should().BeFalse();
        tracker.Close(id).Should().BeFalse();
    }

    /// <summary>Verifies the protocol's order: one offer, candidates only after it, the start signal only after the answer, once.</summary>
    [Fact]
    public void Session_FollowsProtocolOrder()
    {
        // Arrange
        var tracker = new RelaySessionTracker(_clock);
        var id = RelaySessionIds.Create();
        tracker.TryOpen(id, Client).Should().BeTrue();

        // Act and assert
        tracker.TryCandidates(id).Should().BeFalse("candidates come after the offer");
        tracker.TryAnswered(id).Should().BeFalse("there is no offer to answer");
        tracker.TryOffer(id).Should().BeTrue();
        tracker.TryOffer(id).Should().BeFalse("one offer per session");
        tracker.TryPunchStart(id).Should().BeFalse("the start signal comes after the answer");
        tracker.TryAnswered(id).Should().BeTrue();
        tracker.TryAnswered(id).Should().BeFalse("one answer per session");
        tracker.TryPunchStart(id).Should().BeTrue();
        tracker.TryPunchStart(id).Should().BeFalse("one start signal per session");
    }

    /// <summary>Verifies that a fifth candidate message of a session is refused.</summary>
    [Fact]
    public void TryCandidates_FifthMessage_IsRefused()
    {
        // Arrange
        var tracker = new RelaySessionTracker(_clock);
        var id = RelaySessionIds.Create();
        tracker.TryOpen(id, Client);
        tracker.TryOffer(id);

        // Act
        var accepted = Enumerable.Range(0, RelayProtocol.MaxCandidateMessagesPerSide + 1).Select(_ => tracker.TryCandidates(id)).ToArray();

        // Assert
        accepted.Should().Equal(true, true, true, true, false);
    }

    /// <summary>Verifies that the 33rd open session of a server is refused, and a closed one frees its slot.</summary>
    [Fact]
    public void TryOpen_PastServerLimit_IsRefused()
    {
        // Arrange
        var tracker = new RelaySessionTracker(_clock);
        var ids = Enumerable.Range(0, RelayProtocol.MaxSessionsPerServer).Select(_ => RelaySessionIds.Create()).ToArray();
        for (var i = 0; i < ids.Length; i++)
        {
            tracker.TryOpen(ids[i], $"client-{i / RelayProtocol.MaxSessionsPerClient}").Should().BeTrue();
        }

        // Act and assert
        tracker.TryOpen(RelaySessionIds.Create(), "client-other").Should().BeFalse();
        tracker.Close(ids[0]).Should().BeTrue();
        tracker.TryOpen(RelaySessionIds.Create(), "client-other").Should().BeTrue();
    }

    /// <summary>Verifies that one client key cannot hold more than four sessions, and that a repeated ID is refused.</summary>
    [Fact]
    public void TryOpen_PastClientLimitOrRepeatedId_IsRefused()
    {
        // Arrange
        var tracker = new RelaySessionTracker(_clock);
        var first = RelaySessionIds.Create();
        for (var i = 0; i < RelayProtocol.MaxSessionsPerClient; i++)
        {
            tracker.TryOpen(i == 0 ? first : RelaySessionIds.Create(), Client).Should().BeTrue();
        }

        // Act and assert
        tracker.TryOpen(RelaySessionIds.Create(), Client).Should().BeFalse();
        tracker.TryOpen(RelaySessionIds.Create(), "client-b").Should().BeTrue();
        tracker.TryOpen(first, "client-c").Should().BeFalse("the ID is open already");
    }

    /// <summary>Verifies that a session is gone once its lifetime is over, and is reported once.</summary>
    [Fact]
    public void TakeExpired_AfterLifetime_RemovesSession()
    {
        // Arrange
        var tracker = new RelaySessionTracker(_clock);
        var id = RelaySessionIds.Create();
        tracker.TryOpen(id, Client);
        _clock.Advance(TimeSpan.FromMilliseconds(RelayProtocol.SessionLifetimeMs - 1));
        tracker.TakeExpired().Should().BeEmpty();
        _clock.Advance(TimeSpan.FromMilliseconds(1));

        // Act
        var expired = tracker.TakeExpired();

        // Assert
        expired.Should().Equal(id);
        tracker.TakeExpired().Should().BeEmpty();
        tracker.TryOffer(id).Should().BeFalse();
    }

    /// <summary>Verifies that a new connection starts with no sessions.</summary>
    [Fact]
    public void Clear_ForgetsEverySession()
    {
        // Arrange
        var tracker = new RelaySessionTracker(_clock);
        var id = RelaySessionIds.Create();
        tracker.TryOpen(id, Client);

        // Act
        tracker.Clear();

        // Assert
        tracker.TryOffer(id).Should().BeFalse();
    }
}
