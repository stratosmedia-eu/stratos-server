// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ids;

namespace Stratos.Core.Tests.Ids;

/// <summary>Tests for <see cref="UuidV7Generator"/>.</summary>
public sealed class UuidV7GeneratorTests
{
    private static readonly DateTimeOffset _start = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that identifiers are version 7 UUIDs.</summary>
    [Fact]
    public void NewId_Always_ReturnsVersion7()
    {
        // Arrange
        var generator = new UuidV7Generator(new FixedTimeProvider(_start));

        // Act
        var id = generator.NewId();

        // Assert
        id.Version.Should().Be(7);
    }

    /// <summary>Verifies that the timestamp inside the identifier comes from the injected clock, not the system clock.</summary>
    [Fact]
    public void NewId_Always_UsesTheInjectedClock()
    {
        // Arrange
        var generator = new UuidV7Generator(new FixedTimeProvider(_start));

        // Act
        var id = generator.NewId();

        // Assert
        var timestampMs = Convert.ToInt64(id.ToString("N")[..12], 16);
        timestampMs.Should().Be(_start.ToUnixTimeMilliseconds());
    }

    /// <summary>Verifies that an identifier created at a later time sorts after an earlier one.</summary>
    [Fact]
    public void NewId_LaterTime_SortsAfterEarlierId()
    {
        // Arrange
        var clock = new FixedTimeProvider(_start);
        var generator = new UuidV7Generator(clock);

        // Act
        var earlier = generator.NewId();
        clock.UtcNow = _start.AddMilliseconds(1);
        var later = generator.NewId();

        // Assert
        later.CompareTo(earlier).Should().BePositive();
    }

    /// <summary>Verifies that two identifiers created in the same millisecond still differ.</summary>
    [Fact]
    public void NewId_SameMillisecond_ReturnsDifferentIds()
    {
        // Arrange
        var generator = new UuidV7Generator(new FixedTimeProvider(_start));

        // Act
        var first = generator.NewId();
        var second = generator.NewId();

        // Assert
        first.Should().NotBe(second);
    }
}
