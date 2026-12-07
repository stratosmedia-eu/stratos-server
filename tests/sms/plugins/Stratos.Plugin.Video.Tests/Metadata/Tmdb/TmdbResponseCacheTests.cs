// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Video.Metadata.Tmdb;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>Tests the in-memory response cache.</summary>
public sealed class TmdbResponseCacheTests
{
    /// <summary>Verifies that an entry is found until its lifetime ends and then gone.</summary>
    [Fact]
    public void TryGet_AfterLifetime_ForgetsTheEntry()
    {
        // Arrange
        var clock = new ManualClock();
        var cache = new TmdbResponseCache(clock, 10);
        cache.Set("a", "value", TimeSpan.FromMinutes(5));

        // Act
        var before = cache.TryGet("a", out var found);
        clock.Advance(TimeSpan.FromMinutes(6));
        var after = cache.TryGet("a", out _);

        // Assert
        before.Should().BeTrue();
        found.Should().Be("value");
        after.Should().BeFalse();
    }

    /// <summary>Verifies that "not found" (a stored <c>null</c>) is a hit, not a miss.</summary>
    [Fact]
    public void TryGet_StoredNull_IsAHit()
    {
        // Arrange
        var cache = new TmdbResponseCache(new ManualClock(), 10);
        cache.Set("gone", null, TimeSpan.FromHours(1));

        // Act
        var hit = cache.TryGet("gone", out var value);

        // Assert
        hit.Should().BeTrue();
        value.Should().BeNull();
    }

    /// <summary>Verifies that the cache never holds more than its ceiling and keeps the newest entries.</summary>
    [Fact]
    public void Set_MoreThanTheCeiling_DropsTheOldest()
    {
        // Arrange
        var clock = new ManualClock();
        var cache = new TmdbResponseCache(clock, 20);

        // Act
        for (var i = 0; i < 100; i++)
        {
            cache.Set($"key{i}", i, TimeSpan.FromHours(1));
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        // Assert
        cache.TryGet("key99", out _).Should().BeTrue();
        cache.TryGet("key0", out _).Should().BeFalse();
        Enumerable.Range(0, 100).Count(i => cache.TryGet($"key{i}", out _)).Should().BeLessThanOrEqualTo(20);
    }
}
