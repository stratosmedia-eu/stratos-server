// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Streaming;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Tests.Streaming;

/// <summary>When a playback asks for a measurement of a missing video bitrate (ENG-04).</summary>
public sealed class VideoBitrateRequestTests
{
    private static readonly VideoFileVersion _version = new(4096, new DateTimeOffset(2026, 11, 29, 8, 0, 0, TimeSpan.Zero));
    private static readonly Guid _item = Guid.CreateVersion7();

    private readonly IVideoBitrateStore _store = Substitute.For<IVideoBitrateStore>();
    private readonly IBackgroundJobQueue _queue = Substitute.For<IBackgroundJobQueue>();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a video stream without a bitrate, in a file not measured yet, queues one low-priority job.</summary>
    [Fact]
    public async Task RequestAsync_VideoWithoutBitrateNotMeasuredYet_QueuesOneLowPriorityJob()
    {
        // Arrange
        _store.GetUnmeasuredVersionAsync(_item, Arg.Any<CancellationToken>()).Returns(_version);

        // Act
        await new VideoBitrateRequest(_store, _queue).RequestAsync(_item, [Video(0, null), Audio(1)], Cancel);

        // Assert
        await _queue.Received(1).EnqueueAsync(new BackgroundJobRequest("bitrate.measure", _item, BackgroundJobPriority.Low), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a version of the file that was already measured, with or without a result, queues nothing.</summary>
    [Fact]
    public async Task RequestAsync_VersionAlreadyMeasured_QueuesNothing()
    {
        // Arrange
        _store.GetUnmeasuredVersionAsync(_item, Arg.Any<CancellationToken>()).Returns((VideoFileVersion?)null);

        // Act
        await new VideoBitrateRequest(_store, _queue).RequestAsync(_item, [Video(0, null)], Cancel);

        // Assert
        _queue.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that nothing is asked, not even of the database, when the video stream the decision uses states a bitrate
    /// (a later one that states none does not count).
    /// </summary>
    [Fact]
    public async Task RequestAsync_FirstVideoStatesItsBitrate_AsksNothing()
    {
        // Act
        await new VideoBitrateRequest(_store, _queue).RequestAsync(_item, [Video(0, 5_000_000), Video(1, null), Audio(2)], Cancel);

        // Assert
        _store.ReceivedCalls().Should().BeEmpty();
        _queue.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>Verifies that an item without a video stream (music, a file that was not probed) asks nothing.</summary>
    [Fact]
    public async Task RequestAsync_NoVideoStream_AsksNothing()
    {
        // Act
        await new VideoBitrateRequest(_store, _queue).RequestAsync(_item, [Audio(0)], Cancel);
        await new VideoBitrateRequest(_store, _queue).RequestAsync(_item, [], Cancel);

        // Assert
        _store.ReceivedCalls().Should().BeEmpty();
        _queue.ReceivedCalls().Should().BeEmpty();
    }

    private static MediaStreamDto Video(int index, long? bitrate) => new() { Index = index, Kind = MediaStreamKind.Video, Codec = "h264", Bitrate = bitrate };

    private static MediaStreamDto Audio(int index) => new() { Index = index, Kind = MediaStreamKind.Audio, Codec = "aac" };
}
