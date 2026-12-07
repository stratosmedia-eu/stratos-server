// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Stratos.Core.Ids;
using Stratos.Core.Jobs;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;

namespace Stratos.Core.Tests.Jobs;

/// <summary>Tests the parts of the job queue that need no database (TRK-01): the rules, the kinds, and enqueueing.</summary>
public sealed class BackgroundJobQueueTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the kinds read from the handlers: the configured concurrency wins, two handlers of one kind and an invalid kind are refused.</summary>
    [Fact]
    public void Kinds_HandlersWithConcurrencyOverride_BuildsOrRefuses()
    {
        // Arrange
        var options = new BackgroundJobOptions { Concurrency = new() { ["video.trickplay"] = 3 } };

        // Act
        var kinds = new BackgroundJobKinds(Scopes(Handler("video.trickplay"), Handler("music.loudness", maxConcurrency: 2, isAnalysis: false)), options);
        var twice = () => new BackgroundJobKinds(Scopes(Handler("a.b"), Handler("a.b")), options);
        var invalid = () => new BackgroundJobKinds(Scopes(Handler("Video Trickplay")), options);

        // Assert
        kinds.All.Should().BeEquivalentTo([new BackgroundJobKind("video.trickplay", 3, 3, true), new BackgroundJobKind("music.loudness", 2, 3, false)]);
        kinds.MaxAttempts("unknown.kind").Should().Be(BackgroundJobKinds.DefaultMaxAttempts);
        twice.Should().Throw<InvalidOperationException>();
        invalid.Should().Throw<InvalidOperationException>();
    }

    /// <summary>Verifies enqueueing: a queued job with the kind's attempts, the store's identifier back, and a refused kind or payload.</summary>
    [Fact]
    public async Task EnqueueAsync_ValidRequest_StoresAQueuedJob()
    {
        // Arrange
        var store = Substitute.For<IBackgroundJobStore>();
        var existing = Guid.CreateVersion7();
        store.EnqueueAsync(Arg.Any<BackgroundJob>(), Arg.Any<CancellationToken>()).Returns(existing);
        using var signal = new BackgroundJobSignal();
        var time = new FixedTimeProvider(_now);
        var queue = new BackgroundJobQueue(store, new BackgroundJobKinds(Scopes(Handler("video.trickplay", maxAttempts: 5)), new BackgroundJobOptions()), signal, new UuidV7Generator(time), time);
        var item = Guid.CreateVersion7();

        // Act
        var id = await queue.EnqueueAsync(new BackgroundJobRequest("video.trickplay", item, BackgroundJobPriority.Low, "{}"), Cancel);
        var badKind = () => queue.EnqueueAsync(new BackgroundJobRequest("Trickplay!"), Cancel);
        var badPayload = () => queue.EnqueueAsync(new BackgroundJobRequest("video.trickplay", Payload: new string('x', 4_001)), Cancel);

        // Assert
        id.Should().Be(existing);
        await store.Received(1).EnqueueAsync(
            Arg.Is<BackgroundJob>(job => job.Kind == "video.trickplay" && job.ItemId == item && job.Priority == BackgroundJobPriority.Low
                && job.State == BackgroundJobState.Queued && job.MaxAttempts == 5 && job.Attempts == 0 && job.NotBefore == _now),
            Arg.Any<CancellationToken>());
        await badKind.Should().ThrowAsync<ArgumentException>();
        await badPayload.Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>Verifies that progress is clamped to 0–1, ignores not-a-number, and is forgotten when the job stops.</summary>
    [Fact]
    public void Progress_OutOfRangeValues_ClampedAndForgotten()
    {
        // Arrange
        var progress = new BackgroundJobProgress();
        var job = Guid.CreateVersion7();

        // Act + Assert
        progress.Set(job, 1.5);
        progress.Get(job).Should().Be(1);
        progress.Set(job, double.NaN);
        progress.Get(job).Should().Be(1);
        progress.Remove(job);
        progress.Get(job).Should().BeNull();
    }

    private static TimeSpan? Parse(string text) => text.Length == 0 ? null : TimeSpan.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    private static IBackgroundJobHandler Handler(string kind, int maxConcurrency = 1, int maxAttempts = 3, bool isAnalysis = true)
    {
        var handler = Substitute.For<IBackgroundJobHandler>();
        handler.Kind.Returns(kind);
        handler.MaxConcurrency.Returns(maxConcurrency);
        handler.MaxAttempts.Returns(maxAttempts);
        handler.IsAnalysis.Returns(isAnalysis);
        return handler;
    }

    private static IServiceScopeFactory Scopes(params IBackgroundJobHandler[] handlers)
    {
        var services = new ServiceCollection();
        foreach (var handler in handlers)
        {
            services.AddSingleton(handler);
        }

        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }
}
