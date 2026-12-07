// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Stratos.Core.Playback;
using Stratos.MediaServer.Health;
using Stratos.MediaServer.Status;
using Stratos.MediaServer.Tests.Identity;

namespace Stratos.MediaServer.Tests.Status;

/// <summary>Tests the daily removal of old play activity (SECREVIEW L6).</summary>
public sealed class PlayActivityPrunerTests
{
    /// <summary>Verifies that the pruner removes the days older than the retention, counted from today (UTC), without any playback.</summary>
    [Fact]
    public async Task PruneOnceAsync_Today_RemovesDaysBeforeTheRetention()
    {
        // Arrange
        var store = Substitute.For<IPlayActivityStore>();
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));
        var pruner = new PlayActivityPruner(store, clock, new MigrationState(), NullLogger<PlayActivityPruner>.Instance);

        // Act
        await pruner.PruneOnceAsync(TestContext.Current.CancellationToken);

        // Assert
        await store.Received(1).PruneAsync(new DateOnly(2026, 11, 5).AddDays(-PlayActivityRecorder.RetentionDays), TestContext.Current.CancellationToken);
    }
}
