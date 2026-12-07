// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Libraries;
using Stratos.Core.Scanning;
using Stratos.Core.Subtitles;
using Stratos.Core.Subtitles.Commands;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Tests.Streaming;

namespace Stratos.MediaServer.Tests.Subtitles;

/// <summary>A downloaded subtitle in a started host (BAB-02.2): where it lands, that it plays, and that a scan keeps it.</summary>
public sealed class DownloadedSubtitleTests : IDisposable
{
    private const string Croatian = "Dobro jutro, čovječe! Šuma žubori.";
    private const string VideoFolder = "Alpha (2001)";

    private readonly string _folder = Directory.CreateTempSubdirectory("stratos-download-tests-").FullName;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static byte[] SubRip => Encoding.UTF8.GetBytes($"1\n00:00:01,000 --> 00:00:02,500\n{Croatian}\n");

    private string VideoDirectory => Path.Combine(_folder, VideoFolder);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!OperatingSystem.IsWindows() && Directory.Exists(VideoDirectory))
        {
            File.SetUnixFileMode(VideoDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>
    /// Verifies a writable library: the file lands in the <c>Subtitles</c> folder beside the video, plays as WebVTT at once,
    /// and the scan's subtitle phase finds the same file.
    /// </summary>
    [Fact]
    public async Task Store_WritableLibrary_WritesBesideTheVideoAndTheScanFindsIt()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);

        // Act
        var stored = await StoreAsync(world);
        var listed = await ListAsync(world);
        var served = await ServeFirstAsync(world);
        await DiscoverAsync(world);
        var afterScan = await ListAsync(world);

        // Assert
        stored.KeptInDataFolderBecause.Should().BeNull();
        var file = Path.Combine(VideoDirectory, "Subtitles", "Alpha (2001).hrv.srt");
        (await File.ReadAllBytesAsync(file, Cancel)).Should().Equal(SubRip);
        listed.Should().ContainSingle().Which.Path.Should().Be("Alpha (2001)/Subtitles/Alpha (2001).hrv.srt");
        served.Should().Contain(Croatian).And.StartWith("WEBVTT");
        afterScan.Should().ContainSingle().Which.Should().BeEquivalentTo(listed[0], options => options.Excluding(each => each.ModifiedAt));
    }

    /// <summary>
    /// Verifies a read-only video folder: the file is kept in the server's data folder with the reason, plays at once, and
    /// stays listed after the scan's subtitle phase ran again.
    /// </summary>
    [Fact]
    public async Task Store_ReadOnlyFolder_KeepsTheFileInTheDataFolder()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.UserName == "root", "Needs folder permissions that bind the test account.");

        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(VideoDirectory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        // Act
        var first = await StoreAsync(world);
        var second = await StoreAsync(world);
        var served = await ServeFirstAsync(world);
        await DiscoverAsync(world);
        var afterScan = await ListAsync(world);

        // Assert
        first.KeptInDataFolderBecause.Should().Contain("read-only");
        Directory.Exists(Path.Combine(VideoDirectory, "Subtitles")).Should().BeFalse();
        var dataDir = world.Services.GetRequiredService<IOptions<StratosOptions>>().Value.DataDir;
        var kept = Path.Combine(dataDir, "downloaded-subtitles", world.LocalFilm.Id.ToString("N"));
        Directory.EnumerateFiles(kept).Select(Path.GetFileName).Should().BeEquivalentTo("hrv.srt", "hrv.2.srt");
        second.Subtitle.Path.Should().Be("\\hrv.2.srt");
        served.Should().Contain(Croatian).And.StartWith("WEBVTT");
        afterScan.Select(each => (each.Path, each.Language)).Should().Equal(("\\hrv.2.srt", "hrv"), ("\\hrv.srt", "hrv"));
    }

    private static async Task<StoredSubtitle> StoreAsync(StreamWorld world)
    {
        await using var scope = world.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<StoreDownloadedSubtitleHandler>()
            .HandleAsync(new StoreDownloadedSubtitle(world.LocalFilm.Id, "hr", false, "srt", SubRip), Cancel);
        stored.IsSuccess.Should().BeTrue(stored.IsFailure ? stored.Error.Code : null);
        return stored.Value;
    }

    private static Task<IReadOnlyList<ExternalSubtitle>> ListAsync(StreamWorld world) =>
        world.Services.GetRequiredService<IExternalSubtitleStore>().ListAsync(world.LocalFilm.Id, Cancel);

    // The film has no streams in this world, so the first external track is index 0.
    private static async Task<string> ServeFirstAsync(StreamWorld world)
    {
        var served = await world.Services.GetRequiredService<ISubtitleService>().GetAsync(world.LocalFilm.Id, 0, SubtitleFormat.WebVtt, Cancel);
        served.IsSuccess.Should().BeTrue(served.IsFailure ? served.Error.Code : null);
        return Encoding.UTF8.GetString(served.Value.Content);
    }

    // The scan's own subtitle phase (the Video plugin's), as a rescan of the film runs it.
    private static async Task DiscoverAsync(StreamWorld world)
    {
        await using var scope = world.Services.CreateAsyncScope();
        var discovery = scope.ServiceProvider.GetServices<IScanStage>().Single(stage => stage.GetType().Name == "SubtitleDiscoveryStage");
        var library = (await scope.ServiceProvider.GetRequiredService<ILibraryRepository>().GetByIdAsync(world.LocalLibrary.Id, Cancel))!;
        (await discovery.RunAsync(library, world.LocalFilm, Cancel)).IsSuccess.Should().BeTrue();
    }
}
