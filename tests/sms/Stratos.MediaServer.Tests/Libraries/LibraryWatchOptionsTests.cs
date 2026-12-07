// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Scanning;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>The retry schedule of an offline root (NSRC-05).</summary>
public sealed class LibraryWatchOptionsTests
{
    /// <summary>Verifies that the wait doubles with each try and stops at the maximum.</summary>
    /// <param name="attempt">How many tries were made.</param>
    /// <param name="seconds">The expected wait in seconds.</param>
    [Theory]
    [InlineData(0, 30)]
    [InlineData(1, 60)]
    [InlineData(2, 120)]
    [InlineData(5, 900)]
    [InlineData(500, 900)]
    public void OfflineRetryDelay_Attempts_DoublesUpToMaximum(int attempt, int seconds)
    {
        // Arrange
        var options = new LibraryWatchOptions();

        // Act
        var delay = options.OfflineRetryDelay(attempt);

        // Assert
        delay.Should().Be(TimeSpan.FromSeconds(seconds));
    }

    /// <summary>Verifies that a zero initial wait switches the retries off.</summary>
    [Fact]
    public void OfflineRetryDelay_ZeroInitial_ReturnsZero()
    {
        // Arrange
        var options = new LibraryWatchOptions { OfflineRetryInitial = TimeSpan.Zero };

        // Act + Assert
        options.OfflineRetryDelay(3).Should().Be(TimeSpan.Zero);
    }
}
