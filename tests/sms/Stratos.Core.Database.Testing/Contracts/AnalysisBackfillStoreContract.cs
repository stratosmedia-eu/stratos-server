// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Jobs;
using Stratos.Core.Jobs.Backfill;
using Stratos.Sdk;
using Stratos.Sdk.Jobs;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IAnalysisBackfillStore"/> must have on every database provider (GAPS #58): items with a file
/// listed in identifier order after a cursor, by library and kind, and the count of waiting jobs of a kind. Each provider's
/// test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class AnalysisBackfillStoreContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies the listing: only items with a file, only the library and kinds asked for, in order, and after a cursor.</summary>
    [Fact]
    public async Task ListItemIdsAsync_TwoLibraries_FiltersAndPages()
    {
        // Arrange
        var store = await GetAsync<IAnalysisBackfillStore>();
        var libraryA = await SeedLibraryAsync();
        var libraryB = await SeedLibraryAsync();
        var inA = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            inA.Add((await SeedItemAsync(libraryA.Id, libraryA.Roots[0].Id)).Id);
        }

        var inB = (await SeedItemAsync(libraryB.Id, libraryB.Roots[0].Id)).Id;
        await SeedItemAsync(libraryA.Id);

        // Act
        var all = await store.ListItemIdsAsync(libraryA.Id, [ItemKind.Movie], null, 10, Cancel);
        var page = await store.ListItemIdsAsync(libraryA.Id, [ItemKind.Movie], inA[0], 1, Cancel);
        var wrongKind = await store.ListItemIdsAsync(libraryA.Id, [ItemKind.Episode], null, 10, Cancel);
        var noKinds = await store.ListItemIdsAsync(libraryA.Id, [], null, 10, Cancel);
        var everyLibrary = await store.ListItemIdsAsync(null, [ItemKind.Movie], null, 100, Cancel);

        // Assert
        all.Should().Equal(inA.OrderBy(id => id), "the item without a file is left out");
        page.Should().Equal(inA.OrderBy(id => id).Skip(1).Take(1));
        wrongKind.Should().BeEmpty();
        noKinds.Should().BeEmpty();
        everyLibrary.Should().Contain([.. inA, inB]);
    }

    /// <summary>Verifies that queued and running jobs of the kind count, and finished ones and other kinds do not.</summary>
    [Fact]
    public async Task CountOpenJobsAsync_MixedKinds_CountsQueuedAndRunningOfTheKind()
    {
        // Arrange
        var jobs = await GetAsync<IBackgroundJobStore>();
        var store = await GetAsync<IAnalysisBackfillStore>();
        var now = new DateTimeOffset(2026, 10, 18, 9, 0, 0, TimeSpan.Zero);
        var kind = $"test.k{Guid.NewGuid():N}"[..20];
        var other = $"test.o{Guid.NewGuid():N}"[..20];
        var first = await jobs.EnqueueAsync(Job(kind, now.AddMinutes(-3)), Cancel);
        await jobs.EnqueueAsync(Job(kind, now.AddMinutes(-2)), Cancel);
        await jobs.EnqueueAsync(Job(other, now), Cancel);
        await jobs.EnqueueAsync(Job(kind, now.AddMinutes(-1)), Cancel);

        // Act
        var queued = await store.CountOpenJobsAsync(kind, Cancel);
        var claimed = await jobs.ClaimNextAsync([kind], [], now, Cancel);
        var running = await store.CountOpenJobsAsync(kind, Cancel);
        await jobs.CompleteAsync(claimed!.Id, now, Cancel);
        var afterDone = await store.CountOpenJobsAsync(kind, Cancel);

        // Assert
        claimed.Id.Should().Be(first);
        queued.Should().Be(3);
        running.Should().Be(3);
        afterDone.Should().Be(2);
    }

    private static BackgroundJob Job(string kind, DateTimeOffset at) =>
        new(Guid.CreateVersion7(), kind, null, BackgroundJobPriority.Low, BackgroundJobState.Queued, null, 0, 3, null, at, at);
}
