// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Scanning;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Images;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Model;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Music;

/// <summary>
/// The MUS-02 acceptance test: a library of real audio files with messy tags, scanned by the real host (SQLite, local
/// storage, probe, music plugin), resolves to the expected albums, artists, and covers.
/// </summary>
public sealed class MusicLibraryScanTests : IDisposable
{
    private static readonly Guid _wallRelease = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001");
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-music-scan-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that messy tags and folders group into the expected albums, with artists, discs, a compilation, and covers.</summary>
    [Fact]
    public async Task ScanAsync_MessyFixtureLibrary_ResolvesToTheExpectedAlbums()
    {
        // Arrange
        await RequireFfprobeAsync();
        var cover = SkiaImageProcessorTests.Picture(64, 64);

        // Two formats, track numbers in the name and in the tags, the artist spelled two ways, a cover file.
        Tag("ABBA/Arrival (1976)/01 - When I Kissed the Teacher.mp3", file => Album(file, "Arrival", "ABBA", 1, "When I Kissed the Teacher", 1976));
        Tag("ABBA/Arrival (1976)/02 Dancing Queen.flac", file => Album(file, "Arrival", "abba ", 2, "Dancing Queen", 1976));
        await File.WriteAllBytesAsync(Path.Combine(_folder, "ABBA/Arrival (1976)/folder.jpg"), cover, Cancel);

        // One release on two discs in two folders, an embedded cover on the second disc only.
        Tag("Pink Floyd/The Wall/CD1/01 In the Flesh.flac", file => { Album(file, "The Wall", "Pink Floyd", 1, "In the Flesh?", 1979); file.Tag.Disc = 1; file.Tag.MusicBrainzReleaseId = _wallRelease.ToString(); });
        Tag("Pink Floyd/The Wall/CD2/01 Hey You.flac", file => { Album(file, "The Wall", "Pink Floyd", 1, "Hey You", 1979); file.Tag.Disc = 2; file.Tag.MusicBrainzReleaseId = _wallRelease.ToString(); }, cover);

        // Two albums of one title by one artist.
        Tag("Weezer/Weezer (Blue Album)/01 My Name Is Jonas.mp3", file => Album(file, "Weezer", "Weezer", 1, "My Name Is Jonas", 1994));
        Tag("Weezer/Weezer (Green Album)/01 Don't Let Go.mp3", file => Album(file, "Weezer", "Weezer", 1, "Don't Let Go", 2001));

        // A compilation: one track says "Various Artists", the other only COMPILATION=1.
        Tag("Soundtracks/Pulp Fiction/01 Misirlou.mp3", file => { Album(file, "Pulp Fiction", "Various Artists", 1, "Misirlou", 1994); file.Tag.Performers = ["Dick Dale & His Del-Tones"]; });
        Tag("Soundtracks/Pulp Fiction/02 Jungle Boogie.mp3", file =>
        {
            file.Tag.Album = "Pulp Fiction";
            file.Tag.Track = 2;
            file.Tag.Title = "Jungle Boogie";
            file.Tag.Performers = ["Kool & the Gang"];
            ((TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true)).IsCompilation = true;
        });

        // No tags at all: everything from the folder and the file name.
        Tag("Unknown Band - Demo Tape (2001)/03 - Basement Song.ogg", null);

        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Glazba", MediaType.Music, [new LibraryRootDto(StorageKind.Local, _folder)]),
            StratosJson.Options,
            Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;

        // Act
        var first = await ScanAsync(running, library.Id);
        var second = await ScanAsync(running, library.Id);

        // Assert
        first.Added.Should().Be(9, "nine tracks; albums are created by the tags stage, not counted by the scan");
        first.Unresolved.Should().Be(0, "the cover file is skipped, not unresolved");
        second.Should().BeEquivalentTo(new ScanSummary(0, 0, 0, 0, 0, 0, [], [], 0, []));

        await using var scope = running.App.Services.CreateAsyncScope();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        var store = scope.ServiceProvider.GetRequiredService<IMusicStore>();
        var images = scope.ServiceProvider.GetRequiredService<IItemImageStore>();
        var pending = await scope.ServiceProvider.GetRequiredService<IScanStore>().ListDueStagesAsync(library.Id, DateTimeOffset.MaxValue, int.MaxValue, Cancel);
        pending.Should().BeEmpty("every track went through every stage, also the albums without any cover");
        var albums = await AlbumsAsync(running, items, library.Id);
        albums.Keys.Should().BeEquivalentTo(
            ["Arrival", "The Wall", "Weezer (1994)", "Weezer (2001)", "Pulp Fiction", "Demo Tape"]);

        var arrival = albums["Arrival"];
        (await TitlesAsync(items, arrival.Id)).Should().Equal("When I Kissed the Teacher", "Dancing Queen");
        arrival.Year.Should().Be(1976);
        var arrivalDetails = (await store.GetAlbumAsync(arrival.Id, Cancel))!;
        arrivalDetails.ArtistIds.Should().ContainSingle();
        (await store.GetArtistAsync(arrivalDetails.ArtistIds[0], Cancel))!.Name.Should().Be("ABBA");
        (await images.ListAsync(arrival.Id, Cancel)).Should().ContainSingle().Which.Source.Should().Be(ImageSource.Local);

        var wall = albums["The Wall"];
        (await TitlesAsync(items, wall.Id)).Should().BeEquivalentTo(["In the Flesh?", "Hey You"]);
        wall.ExternalIds.Get(ExternalIdKeys.Release).Should().Be(_wallRelease.ToString());
        var wallTracks = await items.GetChildrenAsync(wall.Id, Cancel);
        var discs = new List<int>();
        foreach (var track in wallTracks)
        {
            discs.Add((await store.GetTrackAsync(track.Id, Cancel))!.DiscNumber);
        }

        discs.Should().BeEquivalentTo([1, 2]);
        (await images.ListAsync(wall.Id, Cancel)).Should().ContainSingle().Which.Source.Should().Be(ImageSource.Embedded);

        var pulp = (await store.GetAlbumAsync(albums["Pulp Fiction"].Id, Cancel))!;
        pulp.IsCompilation.Should().BeTrue();
        pulp.AlbumArtist.Should().Be("Various Artists");
        pulp.ArtistIds.Should().BeEmpty();
        (await TitlesAsync(items, albums["Pulp Fiction"].Id)).Should().Equal("Misirlou", "Jungle Boogie");

        var demo = albums["Demo Tape"];
        demo.Year.Should().Be(2001);
        var demoTrack = (await items.GetChildrenAsync(demo.Id, Cancel)).Should().ContainSingle().Subject;
        (demoTrack.Title, demoTrack.IndexNumber).Should().Be(("Basement Song", 3));
        (await store.GetAlbumAsync(demo.Id, Cancel))!.AlbumArtist.Should().Be("Unknown Band");
        demoTrack.DurationMs.Should().BeGreaterThan(0, "the probe ran before the tags");

        (await store.ListArtistsAsync(library.Id, Cancel)).Select(artist => artist.Name).Should().BeEquivalentTo(
            ["ABBA", "Pink Floyd", "Weezer", "Dick Dale & His Del-Tones", "Kool & the Gang", "Unknown Band"]);
    }

    /// <summary>Verifies that a retagged track moves to its new album at the next scan, and that the album it left, now empty, is gone.</summary>
    [Fact]
    public async Task ScanAsync_TrackRetagged_MovesToItsNewAlbum()
    {
        // Arrange
        await RequireFfprobeAsync();
        var path = Tag("Mix/01 Song.mp3", file => Album(file, "First Name", "Band", 1, "Song", 2020));
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Glazba", MediaType.Music, [new LibraryRootDto(StorageKind.Local, _folder)]),
            StratosJson.Options,
            Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        await ScanAsync(running, library.Id);

        // Act
        using (var file = TagLib.File.Create(path))
        {
            file.Tag.Album = "Second Name";
            file.Save();
        }

        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(1));
        await ScanAsync(running, library.Id);

        // Assert
        await using var scope = running.App.Services.CreateAsyncScope();
        var albums = await AlbumsAsync(running, scope.ServiceProvider.GetRequiredService<IMediaItemRepository>(), library.Id);
        albums.Keys.Should().Equal("Second Name");
    }

    private string Tag(string relative, Action<TagLib.File>? tag, byte[]? picture = null)
    {
        var path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "MusicFixtures", "silence" + Path.GetExtension(path)), path, overwrite: true);
        if (tag is null && picture is null)
        {
            return path;
        }

        using var file = TagLib.File.Create(path);
        tag?.Invoke(file);
        if (picture is not null)
        {
            file.Tag.Pictures = [new TagLib.Picture(new TagLib.ByteVector(picture)) { Type = TagLib.PictureType.FrontCover, MimeType = "image/png" }];
        }

        file.Save();
        return path;
    }

    private static void Album(TagLib.File file, string album, string albumArtist, uint track, string title, uint year)
    {
        file.Tag.Album = album;
        file.Tag.AlbumArtists = [albumArtist];
        file.Tag.Performers = [albumArtist];
        file.Tag.Track = track;
        file.Tag.Title = title;
        file.Tag.Year = year;
    }

    // The library's albums by title (with the year when two share a title).
    private static async Task<Dictionary<string, MediaItem>> AlbumsAsync(RunningHost running, IMediaItemRepository items, Guid libraryId)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        var scanStore = scope.ServiceProvider.GetRequiredService<IScanStore>();
        var library = (await scope.ServiceProvider.GetRequiredService<Stratos.Core.Libraries.ILibraryRepository>().GetByIdAsync(libraryId, Cancel))!;
        var albumIds = new HashSet<Guid>();
        foreach (var root in library.Roots)
        {
            foreach (var file in await scanStore.ListFilesAsync(root.Id, Cancel))
            {
                if ((await items.GetByIdAsync(file.ItemId, Cancel))?.ParentId is { } parentId)
                {
                    albumIds.Add(parentId);
                }
            }
        }

        var albums = new List<MediaItem>();
        foreach (var id in albumIds)
        {
            albums.Add((await items.GetByIdAsync(id, Cancel))!);
        }

        albums.Should().OnlyContain(album => album.Kind == ItemKind.Album);
        return albums.ToDictionary(album => albums.Count(other => other.Title == album.Title) > 1 ? $"{album.Title} ({album.Year})" : album.Title);
    }

    private static async Task<string[]> TitlesAsync(IMediaItemRepository items, Guid albumId) =>
        [.. (await items.GetChildrenAsync(albumId, Cancel)).OrderBy(track => track.IndexNumber).Select(track => track.Title)];

    private static async Task<ScanSummary> ScanAsync(RunningHost running, Guid libraryId)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<LibraryScanService>().ScanAsync(new ScanRequest(libraryId), Cancel);
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : null);
        return result.Value;
    }

    // The probe runs before the tags stage; without ffprobe every track would wait at the probe.
    private static async Task RequireFfprobeAsync()
    {
        var ffprobe = Environment.GetEnvironmentVariable("STRATOS_FFMPEG_PATH") is { Length: > 0 } configured
            ? (Directory.Exists(configured) ? Path.Combine(configured, "ffprobe") : Path.Combine(Path.GetDirectoryName(configured) ?? string.Empty, "ffprobe"))
            : "ffprobe";
        try
        {
            using var process = Process.Start(new ProcessStartInfo(ffprobe, "-version") { RedirectStandardOutput = true, RedirectStandardError = true })!;
            await process.WaitForExitAsync(Cancel);
            Assert.SkipUnless(process.ExitCode == 0, "ffprobe did not run (STRATOS_FFMPEG_PATH); the music scan test was skipped.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Skip("ffprobe is not installed (set STRATOS_FFMPEG_PATH or put it on the PATH); the music scan test was skipped.");
        }
    }
}
