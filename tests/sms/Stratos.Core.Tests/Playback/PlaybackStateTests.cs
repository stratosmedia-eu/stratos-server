// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Playback;

namespace Stratos.Core.Tests.Playback;

/// <summary>Tests for the rules and transitions of <see cref="PlaybackState"/>.</summary>
public sealed class PlaybackStateTests
{
    private static readonly Guid _profileId = Samples.NewId();
    private static readonly Guid _itemId = Samples.NewId();

    /// <summary>Verifies that a new state starts at the beginning, not played, never played.</summary>
    [Fact]
    public void Create_Defaults_StartsUnplayedAtZero()
    {
        // Act
        var state = PlaybackState.Create(_profileId, _itemId).Value;

        // Assert
        state.ProfileId.Should().Be(_profileId);
        state.MediaItemId.Should().Be(_itemId);
        state.PositionMs.Should().Be(0);
        state.IsPlayed.Should().BeFalse();
        state.LastPlayedAt.Should().BeNull();
    }

    /// <summary>Verifies that stored values come back unchanged, with the time in UTC.</summary>
    [Fact]
    public void Create_StoredValues_KeepsThemInUtc()
    {
        // Arrange
        var played = new DateTimeOffset(2026, 10, 10, 14, 0, 0, TimeSpan.FromHours(2));

        // Act
        var state = PlaybackState.Create(_profileId, _itemId, 90_000, isPlayed: true, played).Value;

        // Assert
        state.PositionMs.Should().Be(90_000);
        state.IsPlayed.Should().BeTrue();
        state.LastPlayedAt.Should().Be(played);
        state.LastPlayedAt!.Value.Offset.Should().Be(TimeSpan.Zero);
    }

    /// <summary>Verifies that a position cannot be negative.</summary>
    [Fact]
    public void Create_NegativePosition_ReturnsPositionInvalid()
    {
        // Act
        var result = PlaybackState.Create(_profileId, _itemId, -1);

        // Assert
        result.Error.Should().Be(PlaybackStateErrors.PositionInvalid);
    }

    /// <summary>Verifies that both identifiers are required.</summary>
    [Fact]
    public void Create_EmptyIdentifier_Throws()
    {
        // Act
        var noProfile = () => PlaybackState.Create(Guid.Empty, _itemId);
        var noItem = () => PlaybackState.Create(_profileId, Guid.Empty);

        // Assert
        noProfile.Should().Throw<ArgumentException>().WithParameterName("profileId");
        noItem.Should().Throw<ArgumentException>().WithParameterName("mediaItemId");
    }

    /// <summary>Verifies that reporting progress moves the position and the time but leaves the played flag and the original alone.</summary>
    [Fact]
    public void ReportProgress_ValidPosition_ReturnsNewStateWithPositionAndTime()
    {
        // Arrange
        var state = PlaybackState.Create(_profileId, _itemId, 1_000, isPlayed: true, Samples.Now).Value;
        var later = Samples.Now.AddMinutes(5);

        // Act
        var updated = state.ReportProgress(300_000, later).Value;

        // Assert
        updated.PositionMs.Should().Be(300_000);
        updated.LastPlayedAt.Should().Be(later);
        updated.IsPlayed.Should().BeTrue();
        updated.ProfileId.Should().Be(_profileId);
        updated.MediaItemId.Should().Be(_itemId);
        state.PositionMs.Should().Be(1_000);
    }

    /// <summary>Verifies that a negative reported position is rejected.</summary>
    [Fact]
    public void ReportProgress_NegativePosition_ReturnsPositionInvalid()
    {
        // Arrange
        var state = PlaybackState.Create(_profileId, _itemId).Value;

        // Act
        var result = state.ReportProgress(-5, Samples.Now);

        // Assert
        result.Error.Should().Be(PlaybackStateErrors.PositionInvalid);
    }

    /// <summary>Verifies that marking as played sets the flag, resets the position, and records the time.</summary>
    [Fact]
    public void MarkPlayed_InProgressState_ReturnsPlayedAtZero()
    {
        // Arrange
        var state = PlaybackState.Create(_profileId, _itemId, 300_000).Value;

        // Act
        var played = state.MarkPlayed(Samples.Now);

        // Assert
        played.IsPlayed.Should().BeTrue();
        played.PositionMs.Should().Be(0);
        played.LastPlayedAt.Should().Be(Samples.Now);
        played.ProfileId.Should().Be(_profileId);
        played.MediaItemId.Should().Be(_itemId);
    }

    /// <summary>Verifies that marking as not played clears the flag, the position and when it was last played.</summary>
    [Fact]
    public void MarkUnplayed_PlayedState_ReturnsUnplayedAtZeroWithoutLastPlayed()
    {
        // Arrange
        var state = PlaybackState.Create(_profileId, _itemId, 300_000, isPlayed: true, Samples.Now).Value;

        // Act
        var unplayed = state.MarkUnplayed();

        // Assert
        unplayed.IsPlayed.Should().BeFalse();
        unplayed.PositionMs.Should().Be(0);
        unplayed.LastPlayedAt.Should().BeNull();
    }
}
