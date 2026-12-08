// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.MediaServer.Trickplay;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Tests.Trickplay;

/// <summary>Serializes the CPU-bound FFmpeg acceptance test with other server test collections.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TrickplayFfmpegGroup
{
    /// <summary>The collection name.</summary>
    public const string Name = "Trickplay CPU FFmpeg";
}

/// <summary>The trickplay job (TRK-02) with the real FFmpeg: sheets, manifest, idempotence, regeneration, and the queueing. Skipped with a message when FFmpeg is not installed.</summary>
[Collection(TrickplayFfmpegGroup.Name)]
public sealed class TrickplayJobTests : IDisposable
{
    private const long DurationMs = 1_100_000;

    private readonly string _folder = Directory.CreateTempSubdirectory("stratos-trickplay-tests-").FullName;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>
    /// Verifies the acceptance of TRK-02.1: a film of 1,100 s gets 110 thumbnails (one every 10 s, 320 px wide) in two WebP sheets
    /// of 10 × 10, described by the manifest; the elapsed time is written to the test output for the record (PERF-01 measures the
    /// reference machine).
    /// </summary>
    [Fact]
    public async Task RunAsync_Film_WritesWebpSheetsAndManifest()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder, extraArgs: ["--Jobs:Backfill:ScheduledEnabled=false"]);
        var item = await AddFilmAsync(world, world.Clock.GetUtcNow());
        await using var scope = world.Services.CreateAsyncScope();
        var handler = HandlerOf(scope);

        // Act
        var result = await handler.RunAsync(ContextOf(item), Cancel);

        // Assert
        result.Succeeded.Should().BeTrue(result.Error);
        var directory = DirectoryOf(world, item);
        var manifest = await TrickplayJobHandler.ReadManifestAsync(directory, Cancel);
        manifest.Should().NotBeNull();
        (manifest!.IntervalMs, manifest.ThumbnailWidth, manifest.ThumbnailHeight, manifest.Columns, manifest.Rows, manifest.ThumbnailCount, manifest.SheetCount)
            .Should().Be((10_000, 320, 240, 10, 10, 110, 2));
        foreach (var sheet in new[] { "sheet-0.webp", "sheet-1.webp" })
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(directory, sheet), Cancel);
            bytes.Take(4).Should().Equal("RIFF"u8.ToArray());
            bytes.Skip(8).Take(4).Should().Equal("WEBP"u8.ToArray());
        }

        Directory.GetFileSystemEntries(Path.GetDirectoryName(directory)!).Should().ContainSingle("no staging folder is left behind");
    }

    /// <summary>Verifies that a second run for an unchanged file does nothing, and that a changed file (a new modification time) gets new sheets.</summary>
    /// <param name="moviePart">Whether the file is a part of a stacked film.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_UnchangedThenChangedFile_SkipsThenRegenerates(bool moviePart)
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddFilmAsync(world, world.Clock.GetUtcNow(), seconds: 60, moviePart: moviePart);
        await using var scope = world.Services.CreateAsyncScope();
        var handler = HandlerOf(scope);
        (await handler.RunAsync(ContextOf(item), Cancel)).Succeeded.Should().BeTrue();
        var directory = DirectoryOf(world, item);
        var sheet = Path.Combine(directory, "sheet-0.webp");
        var firstWrite = File.GetLastWriteTimeUtc(sheet).AddMinutes(-5);
        File.SetLastWriteTimeUtc(sheet, firstWrite);
        var first = await TrickplayJobHandler.ReadManifestAsync(directory, Cancel);

        // Act
        var again = await handler.RunAsync(ContextOf(item), Cancel);
        var untouched = File.GetLastWriteTimeUtc(sheet);
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        await items.DeleteAsync(item, Cancel);
        await AddItemAsync(world, item, world.Clock.GetUtcNow().AddMinutes(5), 60_000, moviePart);
        var changed = await handler.RunAsync(ContextOf(item), Cancel);
        var second = await TrickplayJobHandler.ReadManifestAsync(directory, Cancel);

        // Assert
        again.Succeeded.Should().BeTrue();
        untouched.Should().Be(firstWrite, "current sprites are not made again");
        changed.Succeeded.Should().BeTrue();
        second!.Fingerprint.Should().NotBe(first!.Fingerprint);
        File.GetLastWriteTimeUtc(sheet).Should().BeAfter(firstWrite);
    }

    /// <summary>Verifies that an added film queues a low-priority trickplay job, and an added album does not.</summary>
    [Fact]
    public async Task ItemAdded_Film_QueuesAJobAndAlbumDoesNot()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var queue = new RecordingQueue();
        var enqueuer = new TrickplayEnqueuer(queue);
        var film = Guid.CreateVersion7();
        var album = Guid.CreateVersion7();
        var now = world.Clock.GetUtcNow();

        // Act
        await enqueuer.HandleAsync(new ItemAdded(film, Guid.CreateVersion7(), ItemKind.Movie, now), Cancel);
        await enqueuer.HandleAsync(new ItemUpdated(album, Guid.CreateVersion7(), ItemKind.Album, now), Cancel);

        // Assert
        queue.Requests.Should().ContainSingle().Which.Should().Be(new BackgroundJobRequest(TrickplayJobHandler.JobKind, film, Stratos.Sdk.Jobs.BackgroundJobPriority.Low));
    }

    private static TrickplayJobHandler HandlerOf(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetServices<IBackgroundJobHandler>().OfType<TrickplayJobHandler>().Single();

    private static BackgroundJobContext ContextOf(Guid item) =>
        new(Guid.CreateVersion7(), TrickplayJobHandler.JobKind, item, null, 1, new Progress<double>());

    private static string DirectoryOf(StreamWorld world, Guid item) =>
        Path.Combine(world.Services.GetRequiredService<IOptions<StratosOptions>>().Value.CacheDir, "trickplay", item.ToString("N"));

    private async Task<Guid> AddFilmAsync(StreamWorld world, DateTimeOffset modified, long seconds = DurationMs / 1000, bool moviePart = false)
    {
        var path = Path.Combine(_folder, "Gamma (2003)", "Gamma (2003).mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await TestFfmpeg.MakeFilmAsync(path, seconds * 1000, Cancel, framesPerSecond: 1);
        return await AddItemAsync(world, Guid.CreateVersion7(), modified, seconds * 1000, moviePart);
    }

    private static async Task<Guid> AddItemAsync(StreamWorld world, Guid id, DateTimeOffset modified, long durationMs, bool moviePart)
    {
        var item = MediaItem.Create(
            id, world.LocalLibrary.Id, moviePart ? ItemKind.MoviePart : ItemKind.Movie, "Gamma", modified,
            parentId: moviePart ? world.LocalFilm.Id : null,
            rootId: world.LocalLibrary.Roots[0].Id, path: "Gamma (2003)/Gamma (2003).mkv", durationMs: durationMs).Value;
        var items = world.Services.GetRequiredService<IMediaItemRepository>();
        (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        (await items.ReplaceStreamsAsync(id, [MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240, isDefault: true).Value], Cancel)).IsSuccess.Should().BeTrue();
        return id;
    }

    private sealed class RecordingQueue : IBackgroundJobQueue
    {
        public List<BackgroundJobRequest> Requests { get; } = [];

        public Task<Guid> EnqueueAsync(BackgroundJobRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(Guid.CreateVersion7());
        }
    }
}
