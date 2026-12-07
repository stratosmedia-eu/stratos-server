// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>Tests the once-per-hash memory of sme fallbacks (D12): a hash is logged once, and the memory is bounded.</summary>
public sealed class SmeFallbackLogTests
{
    /// <summary>Verifies that the same hash is marked once, and that a different hash is marked on its own.</summary>
    [Fact]
    public void TryMark_SameHashTwice_OnlyTheFirstIsMarked()
    {
        // Arrange
        var log = new SmeFallbackLog();

        // Act
        var first = log.TryMark("6badd70b");
        var again = log.TryMark("6badd70b");
        var other = log.TryMark("bb8ceb28");

        // Assert
        first.Should().BeTrue();
        again.Should().BeFalse("the same args hash is logged once per process start");
        other.Should().BeTrue();
    }

    /// <summary>Verifies that the memory is bounded: after more hashes than its capacity, the oldest is forgotten and may be marked again.</summary>
    [Fact]
    public void TryMark_MoreHashesThanCapacity_ForgetsTheOldest()
    {
        // Arrange
        var log = new SmeFallbackLog(capacity: 2);

        // Act
        log.TryMark("a");
        log.TryMark("b");
        log.TryMark("c");
        var oldestAgain = log.TryMark("a");
        var newestStillKnown = log.TryMark("c");

        // Assert
        oldestAgain.Should().BeTrue("the oldest hash was forgotten to make room");
        newestStillKnown.Should().BeFalse();
    }

    /// <summary>Verifies that the hashes of the report's fallback lines are read, each once, and that served lines are ignored.</summary>
    [Fact]
    public void FallbackHashes_ReportWithFallbacksAndServed_ReturnsTheDistinctFallbackHashes()
    {
        // Arrange
        const string report =
            "{\"time\":\"t\",\"version\":\"0.1.34\",\"mode\":\"fallback\",\"family\":null,\"reason\":\"unsupported_option: -protocol_whitelist\",\"args_hash\":\"6badd70b\"}\n" +
            "{\"time\":\"t\",\"version\":\"0.1.34\",\"mode\":\"served\",\"family\":\"hls\",\"args_hash\":\"11111111\"}\n" +
            "{\"time\":\"t\",\"version\":\"0.1.34\",\"mode\":\"fallback\",\"family\":null,\"reason\":\"unsupported_value: -c\",\"args_hash\":\"6badd70b\"}\n" +
            "{\"time\":\"t\",\"version\":\"0.1.34\",\"mode\":\"fallback\",\"family\":null,\"reason\":\"x\",\"args_hash\":\"bb8ceb28\"}\n";

        // Act
        var hashes = SmeFallbackLog.FallbackHashes(report);

        // Assert
        hashes.Should().Equal("6badd70b", "bb8ceb28");
    }
}
