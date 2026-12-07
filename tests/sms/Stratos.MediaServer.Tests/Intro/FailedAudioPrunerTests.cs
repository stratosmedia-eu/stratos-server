// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Intro;

namespace Stratos.MediaServer.Tests.Intro;

/// <summary>Checks the retention boundary for failed fingerprint audio.</summary>
public sealed class FailedAudioPrunerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stratos-failed-audio-tests-").FullName;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Verifies that only top-level WAVs at least seven days old are pruned.</summary>
    [Fact]
    public void Prune_OldDiagnosticWav_RemovesOnlyExpiredTopLevelWavs()
    {
        // Arrange
        var directory = Path.Combine(_folder, "intro", "failed-audio");
        var nested = Path.Combine(directory, "nested");
        Directory.CreateDirectory(nested);
        var now = new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);
        var old = Path.Combine(directory, "old.wav");
        var recent = Path.Combine(directory, "recent.wav");
        var other = Path.Combine(directory, "other.txt");
        var nestedOld = Path.Combine(nested, "nested-old.wav");
        foreach (var path in new[] { old, recent, other, nestedOld }) File.WriteAllText(path, "diagnostic");
        File.SetLastWriteTimeUtc(old, now.AddDays(-7).AddSeconds(-1).UtcDateTime);
        File.SetLastWriteTimeUtc(recent, now.AddDays(-6).UtcDateTime);
        File.SetLastWriteTimeUtc(nestedOld, now.AddDays(-8).UtcDateTime);

        // Act
        var removed = FailedAudioPruner.Prune(_folder, now);

        // Assert
        removed.Should().Be(1);
        File.Exists(old).Should().BeFalse();
        File.Exists(recent).Should().BeTrue();
        File.Exists(other).Should().BeTrue();
        File.Exists(nestedOld).Should().BeTrue();
    }
}
