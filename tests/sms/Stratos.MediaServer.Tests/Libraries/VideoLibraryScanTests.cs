// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Scanning;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>
/// The library scan with the real Video plugin (VID-01 wiring, LIB-03 acceptance): a folder tree of small files made with
/// FFmpeg becomes the expected movies, series, seasons and episodes.
/// </summary>
public sealed class VideoLibraryScanTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-video-scan-{Guid.NewGuid():N}");

    /// <summary>Creates the folder the library reads.</summary>
    public VideoLibraryScanTests() => Directory.CreateDirectory(_folder);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Verifies that scanning a tree of two movies, a series with two seasons, an extras folder, a trailer, a sample, a
    /// disc folder and system folders yields exactly the expected items and parents, and that a rescan changes nothing.
    /// </summary>
    [Fact]
    public async Task ScanAsync_FfmpegFixtureTree_YieldsMoviesSeriesSeasonsAndEpisodes()
    {
        // Arrange
        var sample = Path.Combine(_folder, "..", $"stratos-sample-{Guid.NewGuid():N}.mkv");
        await MakeSampleAsync(sample);
        try
        {
            string[] files =
            [
                "films/Arrival (2016)/Arrival (2016).mkv",
                "films/Arrival (2016)/Trailers/Teaser.mkv",
                "films/Arrival (2016)/Arrival (2016)-trailer.mkv",
                "films/Dune (2021) {tmdb-438631}/Dune (2021).mkv",
                "films/Dune (2021) {tmdb-438631}/sample.mkv",
                "films/Dune (2021) {tmdb-438631}/Extras/Making of.mkv",
                "films/Heat (1995)/Heat (1995) cd1.mkv",
                "films/Heat (1995)/Heat (1995) cd2.mkv",
                "films/Old Disc (1999)/VIDEO_TS/VTS_01_1.vob",
                "series/Show (2019) {tvdb-123}/Season 1/Show S01E01.mkv",
                "series/Show (2019) {tvdb-123}/Season 1/Show S01E02.mkv",
                "series/Show (2019) {tvdb-123}/Season 1/Show S01E03-E04.mkv",
                "series/Show (2019) {tvdb-123}/Season 2/Show S02E01.mkv",
                "series/Show (2019) {tvdb-123}/Specials/Show S00E01.mkv",
                "films/@eaDir/Arrival (2016).mkv",
                "films/#recycle/Deleted (2000).mkv",
                "films/Arrival (2016)/poster.jpg",
            ];
            foreach (var file in files)
            {
                var target = Path.Combine(_folder, file);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(sample, target);
            }

            using var host = TestHost.Create();
            await using var running = await host.StartAsync(cancellationToken: Cancel);
            await running.SignInAsAdminAsync(Cancel);
            var library = await CreateLibraryAsync(running, "Films", Path.Combine(_folder, "films"), LibraryContent.Films);
            var seriesLibrary = await CreateLibraryAsync(running, "Series", Path.Combine(_folder, "series"), LibraryContent.Series);

            // Act
            var first = await ScanAsync(running, library.Id);
            var firstSeries = await ScanAsync(running, seriesLibrary.Id);
            IReadOnlyList<MediaItemSummaryDto> listed = [.. await ListTopLevelAsync(running, library.Id), .. await ListTopLevelAsync(running, seriesLibrary.Id)];
            var second = await ScanAsync(running, library.Id);
            var secondSeries = await ScanAsync(running, seriesLibrary.Id);

            // Assert
            first.Added.Should().Be(4); // 4 movies, one a disc folder and one in two parts
            firstSeries.Added.Should().Be(5); // 5 episodes; series and seasons are containers
            first.Updated.Should().Be(1, "the second part of Heat joined its item");
            first.Unresolved.Should().Be(0);
            second.Should().BeEquivalentTo(new ScanSummary(0, 0, 0, 0, 0, 0, [], [], 0, []));
            secondSeries.Should().BeEquivalentTo(new ScanSummary(0, 0, 0, 0, 0, 0, [], [], 0, []));
            var scanStore = running.App.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<IScanStore>();
            var heatFiles = (await scanStore.ListFilesAsync(library.Roots![0].Id!.Value, Cancel)).Where(file => file.Path.StartsWith("Heat (1995)/", StringComparison.Ordinal)).ToArray();
            heatFiles.Select(file => file.ItemId).Distinct().Should().ContainSingle("both parts are files of one item");
            heatFiles.Count(file => file.PartId is not null).Should().Be(1);
            // The library listing shows the top level; seasons and episodes are read through their parents.
            await using var scope = running.App.Services.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
            listed.Select(item => (item.Kind.Value, item.Title)).Should().BeEquivalentTo(
                [("movie", "Arrival"), ("movie", "Dune"), ("movie", "Heat"), ("movie", "Old Disc"), ("series", "Show")]);
            var arrival = listed.Single(item => item.Title == "Arrival");
            arrival.Year.Should().Be(2016);
            arrival.ExternalIds.Values.Should().BeEmpty();
            listed.Single(item => item.Title == "Dune").ExternalIds.Tmdb.Should().Be("438631");
            var series = listed.Single(item => item.Kind == ItemKind.Series);
            series.Year.Should().Be(2019);
            series.ExternalIds.Tvdb.Should().Be("123");
            var seasons = await repository.GetChildrenAsync(series.Id, Cancel);
            seasons.Select(season => (season.Kind.Value, season.Title)).Should().BeEquivalentTo(
                [("season", "Season 1"), ("season", "Season 2"), ("season", "Specials")]);
            var episodes = new Dictionary<string, string[]>();
            var numbers = new Dictionary<string, (int?, int?)[]>();
            foreach (var season in seasons)
            {
                var children = await repository.GetChildrenAsync(season.Id, Cancel);
                children.Should().OnlyContain(episode => episode.Kind == ItemKind.Episode);
                episodes[season.Title] = [.. children.Select(episode => episode.Title).Order()];
                numbers[season.Title] = [.. children.Select(episode => (episode.IndexNumber, episode.IndexNumberEnd))];
            }

            episodes.Should().BeEquivalentTo(new Dictionary<string, string[]>
            {
                ["Season 1"] = ["Show S01E01", "Show S01E02", "Show S01E03-E04"],
                ["Season 2"] = ["Show S02E01"],
                ["Specials"] = ["Show S00E01"],
            });

            // The children come back in episode order, with the numbers the naming parser read.
            numbers["Season 1"].Should().Equal((1, null), (2, null), (3, 4));
            numbers["Specials"].Should().Equal((1, null));
            seasons.ToDictionary(season => season.Title, season => season.IndexNumber).Should().BeEquivalentTo(
                new Dictionary<string, int?> { ["Season 1"] = 1, ["Season 2"] = 2, ["Specials"] = 0 });
        }
        finally
        {
            File.Delete(sample);
        }
    }

    /// <summary>
    /// Verifies that a Films library keeps scene-style film names as films, and that a Series library resolves episodes while leaving films unresolved.
    /// </summary>
    [Fact]
    public async Task ScanAsync_LibraryContent_DecidesFilmsAndEpisodes()
    {
        // Arrange
        var sample = Path.Combine(_folder, "..", $"stratos-sample-{Guid.NewGuid():N}.mkv");
        await MakeSampleAsync(sample);
        try
        {
            string[] films =
            [
                "films/2 Fast 2 Furious (2003)/2.Fast.2.Furious.2003.1080p.BrRip.x264.mkv",
                "films/Alien 3 (1992)/Alien.3.1992.mkv",
                "films/Blade Runner 2049 (2017)/Blade.Runner.2049.2017.mkv",
            ];
            string[] series =
            [
                "series/Allo Allo/01 - Allo Allo S1E00 - The British Are Coming.mkv",
                "series/Allo Allo/Allo Allo S01E01.mkv",
                "series/Naruto/Naruto.026-027.mkv",
                "series/Stray Movie (2001)/Stray Movie (2001).mkv",
            ];
            foreach (var file in films.Concat(series))
            {
                var target = Path.Combine(_folder, file);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(sample, target);
            }

            using var host = TestHost.Create();
            await using var running = await host.StartAsync(cancellationToken: Cancel);
            await running.SignInAsAdminAsync(Cancel);
            var filmsLibrary = await CreateLibraryAsync(running, "Films", Path.Combine(_folder, "films"), LibraryContent.Films);
            var seriesLibrary = await CreateLibraryAsync(running, "Series", Path.Combine(_folder, "series"), LibraryContent.Series);

            // Act
            var filmsScan = await ScanAsync(running, filmsLibrary.Id);
            var seriesScan = await ScanAsync(running, seriesLibrary.Id);
            var inFilms = await ListTopLevelAsync(running, filmsLibrary.Id);
            var inSeries = await ListTopLevelAsync(running, seriesLibrary.Id);
            await using var scope = running.App.Services.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();

            // Assert
            string[] expectedFilms = ["2 Fast 2 Furious", "Alien 3", "Blade Runner 2049"];
            filmsScan.Added.Should().Be(3);
            filmsScan.Unresolved.Should().Be(0);
            inFilms.Select(item => (item.Kind.Value, item.Title)).Should().BeEquivalentTo(expectedFilms.Select(title => ("movie", title)));
            seriesScan.Added.Should().Be(3, "the special, the first episode and the double episode");
            seriesScan.Unresolved.Should().Be(1, "a film in a Series library stays out");
            inSeries.Select(item => (item.Kind.Value, item.Title)).Should().BeEquivalentTo([("series", "Allo Allo"), ("series", "Naruto")]);
            var allo = inSeries.Single(item => item.Title == "Allo Allo");
            var seasons = await repository.GetChildrenAsync(allo.Id, Cancel);
            seasons.Should().ContainSingle().Which.Title.Should().Be("Season 1");
            (await repository.GetChildrenAsync(seasons[0].Id, Cancel)).Select(episode => episode.IndexNumber).Should().Equal(0, 1);
            var narutoSeasons = await repository.GetChildrenAsync(inSeries.Single(item => item.Title == "Naruto").Id, Cancel);
            var pair = (await repository.GetChildrenAsync(narutoSeasons.Single().Id, Cancel)).Single();
            (pair.IndexNumber, pair.IndexNumberEnd).Should().Be((26, 27));
        }
        finally
        {
            File.Delete(sample);
        }
    }

    private static async Task<LibraryDto> CreateLibraryAsync(RunningHost running, string name, string folder, LibraryContent content)
    {
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest(name, MediaType.Video, [new LibraryRootDto(StorageKind.Local, folder)], content),
            StratosJson.Options,
            Cancel);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
    }

    private static async Task<IReadOnlyList<MediaItemSummaryDto>> ListTopLevelAsync(RunningHost running, Guid libraryId) =>
        (await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>(
            $"/api/v1/libraries/{libraryId}/items?pageSize=100", StratosJson.Options, Cancel))!.Items;

    private static async Task<ScanSummary> ScanAsync(RunningHost running, Guid libraryId)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<LibraryScanService>().ScanAsync(new ScanRequest(libraryId), Cancel);
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : null);
        return result.Value;
    }

    /// <summary>Makes a one-second black Matroska file with FFmpeg, or skips the test when FFmpeg is not installed.</summary>
    private static async Task MakeSampleAsync(string path)
    {
        var ffmpeg = Environment.GetEnvironmentVariable("STRATOS_FFMPEG_PATH") is { Length: > 0 } configured
            ? (Directory.Exists(configured) ? Path.Combine(configured, "ffmpeg") : configured)
            : "ffmpeg";
        var info = new ProcessStartInfo(ffmpeg) { RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in new[] { "-v", "error", "-y", "-f", "lavfi", "-i", "color=c=black:s=64x64:d=1:r=10", "-c:v", "mpeg4", path })
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info)!;
            await process.WaitForExitAsync(Cancel);
            Assert.SkipUnless(process.ExitCode == 0 && File.Exists(path), "FFmpeg could not make the test media (STRATOS_FFMPEG_PATH).");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Skip("FFmpeg is not installed (set STRATOS_FFMPEG_PATH or put ffmpeg on the PATH); the fixture scan test was skipped.");
        }
    }
}
