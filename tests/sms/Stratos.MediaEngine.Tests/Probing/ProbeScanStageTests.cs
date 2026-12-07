// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Stratos.Core.Ffmpeg;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Probing;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Playback;

namespace Stratos.MediaEngine.Tests.Probing;

/// <summary>Tests the probing phase of the scan (ENG-03) with a fake prober and repository.</summary>
public sealed class ProbeScanStageTests
{
    private static readonly string _rootPath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "stratos-media"));

    private static readonly DateTimeOffset _now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly IMediaProber _prober = Substitute.For<IMediaProber>();
    private readonly IMediaItemRepository _items = Substitute.For<IMediaItemRepository>();
    private readonly IMediaInputResolver _inputs = Substitute.For<IMediaInputResolver>();
    private int _revoked;

    /// <summary>Answers like the real resolver: a local root gives the file's path, any other a loopback URL.</summary>
    public ProbeScanStageTests()
    {
        _inputs.ResolveAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var root = call.Arg<StorageRoot>();
                var path = call.Arg<string>();
                var input = root.Kind == StorageKind.Local
                    ? MediaInput.FromFile(Path.Combine(root.Location, path.Replace('/', Path.DirectorySeparatorChar)))
                    : MediaInput.FromLoopbackUrl(new Uri("http://127.0.0.1:41000/media/lease/" + Uri.EscapeDataString(Path.GetFileName(path)) + "?token=secret"));
                return Result.Success(new MediaInputLease(input, () => Interlocked.Increment(ref _revoked)));
            });
    }

    private static (Library Library, MediaItem Item) Create(StorageKind kind, MediaType type = MediaType.Video, string path = "Filmovi/Film (2020).mkv")
    {
        var location = kind == StorageKind.Local ? _rootPath : "smb://nas/media";
        var root = LibraryRoot.Create(Guid.CreateVersion7(), kind, location).Value;
        var library = Library.Create(Guid.CreateVersion7(), "Filmovi", type, [root], "video", _now, content: type == MediaType.Video ? Stratos.Sdk.Libraries.LibraryContent.Films : null).Value;
        var item = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Movie, "Film", _now, rootId: root.Id, path: path).Value;
        return (library, item);
    }

    private static MediaInfo Info(long? durationMs)
    {
        var stream = MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 180).Value;
        return new MediaInfo("matroska,webm", durationMs, null, [new ProbedTrack(stream)], []);
    }

    private ProbeScanStage Stage() => new(_prober, _inputs, new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), _items, NullLogger<ProbeScanStage>.Instance);

    /// <summary>Verifies that a successful probe stores the streams and the running time in ms.</summary>
    [Fact]
    public async Task RunAsync_LocalFile_StoresStreamsAndDuration()
    {
        var (library, item) = Create(StorageKind.Local);
        _prober.ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>()).Returns(Info(5400000));
        _items.ReplaceStreamsAsync(item.Id, Arg.Any<IReadOnlyList<MediaStream>>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        await _prober.Received(1).ProbeAsync(
            Arg.Is<MediaInput>(input => input.Location == Path.Combine(_rootPath, "Filmovi", "Film (2020).mkv")),
            Arg.Any<CancellationToken>());
        await _items.Received(1).ReplaceStreamsAsync(item.Id, Arg.Is<IReadOnlyList<MediaStream>>(streams => streams.Count == 1), Arg.Any<CancellationToken>());
        await _items.Received(1).UpdateAsync(Arg.Is<MediaItem>(updated => updated.Id == item.Id && updated.DurationMs == 5400000), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an unchanged running time is not written again.</summary>
    [Fact]
    public async Task RunAsync_SameDuration_DoesNotUpdateTheItem()
    {
        var (library, item) = Create(StorageKind.Local);
        item = item.WithDuration(1000).Value;
        _prober.ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>()).Returns(Info(1000));
        _items.ReplaceStreamsAsync(item.Id, Arg.Any<IReadOnlyList<MediaStream>>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        await _items.DidNotReceive().UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a file on a share is probed through the loopback input and its lease is released afterwards (NSRC-04).</summary>
    [Fact]
    public async Task RunAsync_SmbRoot_ProbesThroughTheLoopbackInputAndReleasesIt()
    {
        var (library, item) = Create(StorageKind.Smb);
        _prober.ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>()).Returns(Info(1000));
        _items.ReplaceStreamsAsync(item.Id, Arg.Any<IReadOnlyList<MediaStream>>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        await _prober.Received(1).ProbeAsync(Arg.Is<MediaInput>(input => input.Kind == MediaInputKind.LoopbackHttp), Arg.Any<CancellationToken>());
        _revoked.Should().Be(1);
    }

    /// <summary>Verifies that an offline share fails the phase for the item (retried later) without probing or marking anything.</summary>
    [Fact]
    public async Task RunAsync_ShareOffline_ReturnsTheErrorWithoutProbing()
    {
        var (library, item) = Create(StorageKind.Smb);
        _inputs.ResolveAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns((Result<MediaInputLease>)StorageErrors.Offline("the share does not answer"));

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.Error.Code.Should().Be(StorageErrors.OfflineCode);
        await _prober.DidNotReceive().ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a file that is gone is skipped by the probe (the scan decides what is missing).</summary>
    [Fact]
    public async Task RunAsync_FileGone_IsSkipped()
    {
        var (library, item) = Create(StorageKind.Smb);
        _inputs.ResolveAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns((Result<MediaInputLease>)StorageErrors.NotFound);

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        await _prober.DidNotReceive().ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a server without FFmpeg skips the phase instead of failing every item.</summary>
    [Fact]
    public async Task RunAsync_FfmpegUnavailable_IsSkipped()
    {
        var (library, item) = Create(StorageKind.Local);
        _prober.ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>()).Returns(FfmpegErrors.Unavailable);

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        await _items.DidNotReceive().ReplaceStreamsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyList<MediaStream>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a file ffprobe cannot read is skipped, so the metadata and images phases still run for the item.</summary>
    [Fact]
    public async Task RunAsync_UnreadableFile_IsSkipped()
    {
        var (library, item) = Create(StorageKind.Local);
        _prober.ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>()).Returns(FfmpegErrors.Failed(1));

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that a timeout fails the phase for the item (the pipeline retries it).</summary>
    [Fact]
    public async Task RunAsync_ProbeTimedOut_ReturnsTheError()
    {
        var (library, item) = Create(StorageKind.Local);
        _prober.ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>()).Returns(FfmpegErrors.TimedOut);

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.Error.Should().Be(FfmpegErrors.TimedOut);
    }

    /// <summary>Verifies that ebook libraries are not probed.</summary>
    [Fact]
    public async Task RunAsync_EbookLibrary_IsNotProbed()
    {
        var (library, item) = Create(StorageKind.Local, MediaType.Ebook, "Books/a.epub");

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        await _prober.DidNotReceive().ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that the resolver's input for a file whose name has the characters a shell would misread reaches the prober unchanged, as one absolute path.</summary>
    [Fact]
    public async Task RunAsync_HostileFileName_ReachesTheProberAsOneAbsolutePath()
    {
        var (library, item) = Create(StorageKind.Local, path: "-y; rm -rf ~/$(id).mkv");
        _prober.ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>()).Returns(Info(null));
        _items.ReplaceStreamsAsync(item.Id, Arg.Any<IReadOnlyList<MediaStream>>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

        var result = await Stage().RunAsync(library, item, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        await _prober.Received(1).ProbeAsync(Arg.Is<MediaInput>(input => input.Location == Path.Combine(_rootPath, "-y; rm -rf ~", "$(id).mkv")), Arg.Any<CancellationToken>());
    }
}
