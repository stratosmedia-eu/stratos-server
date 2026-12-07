// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming;

namespace Stratos.Core.Tests.Streaming;

/// <summary>The lifetime of a stream token: duration + 30 minutes, clamped to 1–12 hours (STR-01.2).</summary>
public sealed class StreamTokenLifetimeTests
{
    /// <summary>Verifies the rule for short, ordinary, long, and unknown durations.</summary>
    /// <param name="durationMinutes">The duration of the media in minutes, or <c>null</c> when unknown; negative is invalid.</param>
    /// <param name="expectedMinutes">The expected lifetime in minutes.</param>
    [Theory]
    [InlineData(0, 60)]
    [InlineData(5, 60)]
    [InlineData(30, 60)]
    [InlineData(31, 61)]
    [InlineData(120, 150)]
    [InlineData(690, 720)]
    [InlineData(700, 720)]
    [InlineData(100_000, 720)]
    [InlineData(null, 720)]
    [InlineData(-5, 720)]
    public void For_Duration_IsDurationPlusMarginClamped(int? durationMinutes, int expectedMinutes)
    {
        // Act
        var lifetime = StreamTokenLifetime.For(durationMinutes is { } minutes ? minutes * 60_000L : null);

        // Assert
        lifetime.Should().Be(TimeSpan.FromMinutes(expectedMinutes));
    }

    /// <summary>Verifies that the largest duration a long can hold is clamped, not overflowed.</summary>
    [Fact]
    public void For_HugeDuration_IsTheMaximum()
    {
        StreamTokenLifetime.For(long.MaxValue).Should().Be(StreamTokenLifetime.Maximum);
    }
}
