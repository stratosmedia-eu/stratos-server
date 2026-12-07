// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items.Queries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.MediaServer.Jobs;
using Stratos.MediaServer.Scanning;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Tests.Jobs;

/// <summary>Verifies the rating backfill queues metadata refreshes for items without usable ratings.</summary>
public sealed class RatingsBackfillJobHandlerTests
{
    private static readonly CancellationToken _cancel = TestContext.Current.CancellationToken;

    /// <summary>Verifies unrated items are requested for refresh and their libraries are scanned once.</summary>
    [Fact]
    public async Task RunAsync_UnratedItems_QueuesMetadataAndStartsEachLibraryScan()
    {
        var firstLibrary = Guid.CreateVersion7();
        var secondLibrary = Guid.CreateVersion7();
        var items = Substitute.For<IUnratedItemQueries>();
        var scanStore = Substitute.For<IScanStore>();
        var scanStarter = new FakeScanStarter();
        var requests = new MetadataRefreshRequests();
        UnratedItem[] unrated =
        [
            new(Guid.CreateVersion7(), "First", ItemKind.Movie, firstLibrary, MediaType.Video),
            new(Guid.CreateVersion7(), "Second", ItemKind.Episode, firstLibrary, MediaType.Video),
            new(Guid.CreateVersion7(), "Third", ItemKind.Movie, secondLibrary, MediaType.Video),
        ];
        items.ListAsync(Arg.Any<PageRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var page = call.Arg<PageRequest>();
            return PagedResult.Create<UnratedItem>([.. unrated], page, unrated.Length);
        });
        scanStore.QueueMetadataManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>>().Count);
        var handler = new RatingsBackfillJobHandler(items, scanStore, requests, scanStarter);

        var result = await handler.RunAsync(Context(), _cancel);

        result.Succeeded.Should().BeTrue();
        unrated.Should().OnlyContain(item => requests.IsRequested(item.Id));
        await scanStore.Received(1).QueueMetadataManyAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && unrated.Take(2).All(item => ids.Contains(item.Id))), _cancel);
        await scanStore.Received(1).QueueMetadataManyAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(unrated[2].Id)), _cancel);
        scanStarter.Requests.Select(request => request.LibraryId).Should().BeEquivalentTo([firstLibrary, secondLibrary]);
    }

    /// <summary>Verifies an empty unrated set completes without queueing work.</summary>
    [Fact]
    public async Task RunAsync_NoUnratedItems_CompletesWithoutStartingScans()
    {
        var items = Substitute.For<IUnratedItemQueries>();
        var scanStore = Substitute.For<IScanStore>();
        var scanStarter = new FakeScanStarter();
        items.ListAsync(Arg.Any<PageRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
            PagedResult.Create<UnratedItem>([], call.Arg<PageRequest>(), 0));
        var handler = new RatingsBackfillJobHandler(items, scanStore, new MetadataRefreshRequests(), scanStarter);

        var result = await handler.RunAsync(Context(), _cancel);

        result.Succeeded.Should().BeTrue();
        await scanStore.DidNotReceive().QueueMetadataManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        scanStarter.Requests.Should().BeEmpty();
    }

    private static BackgroundJobContext Context() => new(
        Guid.CreateVersion7(), RatingsBackfillJobHandler.JobKind, null, null, 1, new Progress<double>());

    private sealed class FakeScanStarter : ILibraryScanStarter
    {
        public List<ScanRequest> Requests { get; } = [];

        public Result TryStart(ScanRequest request)
        {
            Requests.Add(request);
            return Result.Success();
        }
    }
}
