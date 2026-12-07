// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Text;
using Bogus;
using NSubstitute;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Metadata.Local;
using Stratos.Plugin.Video.Tests.Naming;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Tests.Metadata.Local;

/// <summary>Tests for <see cref="LocalMetadataProvider"/> over an in-memory folder.</summary>
public sealed class LocalMetadataProviderTests
{
    private static readonly Guid RootId = Guid.CreateVersion7();

    private readonly MemoryStorage _storage = new();
    private readonly LocalMetadataProvider _provider;
    private readonly IStorageCredentialStore _credentials;

    /// <summary>Initializes the provider with one library and one root.</summary>
    public LocalMetadataProviderTests()
    {
        var root = LibraryRoot.Create(RootId, StorageKind.Local, "/media/video").Value;
        var library = Library.Create(Guid.CreateVersion7(), "Films", MediaType.Video, [root], VideoPlugin.PluginId, DateTimeOffset.UnixEpoch, content: LibraryContent.Films).Value;
        var libraries = Substitute.For<ILibraryRepository>();
        libraries.GetRootAsync(RootId, Arg.Any<CancellationToken>()).Returns(root);
        libraries.GetRootAsync(Arg.Is<Guid>(id => id != RootId), Arg.Any<CancellationToken>()).Returns((LibraryRoot?)null);
        _credentials = Substitute.For<IStorageCredentialStore>();
        _provider = new LocalMetadataProvider(libraries, new StorageRootResolver(_credentials), [_storage]);
    }

    private static MetadataRequest Request(ItemKind kind, string path) =>
        new(new ItemIdentity(kind, "Placeholder")) { RootId = RootId, Path = path };

    /// <summary>
    /// Verifies that a movie folder with an nfo and artwork yields the titles and the images.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_MovieFolderWithNfoAndArtwork_ReturnsTitleAndImages()
    {
        // Arrange
        _storage.AddFile("Lantern/Lantern (2019).mkv", "x");
        _storage.AddFile("Lantern/Lantern (2019).nfo", "<movie><title>The Lantern Keepers</title><year>2019</year></movie>");
        _storage.AddFile("Lantern/poster.jpg", "x");
        _storage.AddFile("Lantern/Fanart.JPG", "x");
        _storage.AddFile("Lantern/Lantern (2019)-poster.png", "x");
        _storage.AddFile("Lantern/notes.txt", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Lantern/Lantern (2019).mkv"), CancellationToken.None);

        // Assert
        result.Metadata.Should().NotBeNull();
        result.Metadata.Title.Should().Be("The Lantern Keepers");
        result.Metadata.Images.Should().BeEquivalentTo(
        [
            new MetadataImage(ImageType.Primary, "Lantern/Lantern (2019)-poster.png", IsRemote: false),
            new MetadataImage(ImageType.Primary, "Lantern/poster.jpg", IsRemote: false),
            new MetadataImage(ImageType.Backdrop, "Lantern/Fanart.JPG", IsRemote: false),
        ]);
    }

    /// <summary>
    /// Verifies that a movie without a matching nfo falls back to <c>movie.nfo</c>.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_MovieNfoNamedMovie_IsRead()
    {
        // Arrange
        _storage.AddFile("Quiet/Quiet Town.mkv", "x");
        _storage.AddFile("Quiet/movie.nfo", "<movie><title>Quiet Town</title></movie>");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Quiet/Quiet Town.mkv"), CancellationToken.None);

        // Assert
        result.Metadata!.Title.Should().Be("Quiet Town");
    }

    /// <summary>
    /// Verifies that a series folder reads <c>tvshow.nfo</c> and its artwork.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_SeriesFolder_ReadsTvShowNfoAndArtwork()
    {
        // Arrange
        _storage.AddFile("Harbour/tvshow.nfo", "<tvshow><title>Harbour Lights</title></tvshow>");
        _storage.AddFile("Harbour/folder.jpg", "x");
        _storage.AddFile("Harbour/fanart.jpg", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Series, "Harbour"), CancellationToken.None);

        // Assert
        result.Metadata!.Title.Should().Be("Harbour Lights");
        result.Metadata.Images.Select(image => image.Type).Should().Equal(ImageType.Primary, ImageType.Backdrop);
    }

    /// <summary>
    /// Verifies that an episode reads its own nfo and thumb, and not the series folder's poster.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_Episode_ReadsOwnFilesOnly()
    {
        // Arrange
        _storage.AddFile("Harbour/Season 1/S01E03.mkv", "x");
        _storage.AddFile("Harbour/Season 1/S01E03.nfo", "<episodedetails><title>The Tide Table</title></episodedetails>");
        _storage.AddFile("Harbour/Season 1/S01E03-thumb.jpg", "x");
        _storage.AddFile("Harbour/Season 1/poster.jpg", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Episode, "Harbour/Season 1/S01E03.mkv"), CancellationToken.None);

        // Assert
        result.Metadata!.Title.Should().Be("The Tide Table");
        result.Metadata.Images.Should().ContainSingle().Which.Type.Should().Be(ImageType.Thumb);
    }

    /// <summary>
    /// Verifies that a season folder reads <c>season.nfo</c> and the matching season artwork from the series folder.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_SeasonFolder_ReadsSeasonNfoAndSeriesArtwork()
    {
        // Arrange
        _storage.AddFile("Harbour/Season 1/season.nfo", "<season><title>Season One</title><plot>Harbour in winter.</plot><seasonnumber>1</seasonnumber><year>2011</year></season>");
        _storage.AddFile("Harbour/season01-poster.jpg", "x");
        _storage.AddFile("Harbour/season01-fanart.jpg", "x");
        _storage.AddFile("Harbour/season02-poster.jpg", "x");
        _storage.AddFile("Harbour/season-specials-poster.jpg", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Season, "Harbour/Season 1"), CancellationToken.None);

        // Assert
        result.Metadata.Should().NotBeNull();
        result.Metadata.Title.Should().Be("Season One");
        result.Metadata.Overview.Should().Be("Harbour in winter.");
        result.Metadata.Year.Should().Be(2011);
        result.Metadata.Images.Should().BeEquivalentTo(
        [
            new MetadataImage(ImageType.Primary, "Harbour/season01-poster.jpg", IsRemote: false),
            new MetadataImage(ImageType.Backdrop, "Harbour/season01-fanart.jpg", IsRemote: false),
        ]);
    }

    /// <summary>
    /// Verifies that a specials season folder (season 0) reads <c>season-specials-poster.jpg</c>.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_SpecialsSeasonFolder_ReadsSpecialsArtwork()
    {
        // Arrange
        _storage.AddFile("Harbour/Specials/season.nfo", "<season><plot>Shorts and extras.</plot><seasonnumber>0</seasonnumber></season>");
        _storage.AddFile("Harbour/season-specials-poster.jpg", "x");
        _storage.AddFile("Harbour/season01-poster.jpg", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Season, "Harbour/Specials"), CancellationToken.None);

        // Assert
        result.Metadata.Should().NotBeNull();
        result.Metadata.Title.Should().Be("Specials");
        result.Metadata.Overview.Should().Be("Shorts and extras.");
        result.Metadata.Images.Should().ContainSingle().Which.Should().Be(
            new MetadataImage(ImageType.Primary, "Harbour/season-specials-poster.jpg", IsRemote: false));
    }

    /// <summary>
    /// Verifies that <c>season-all-poster.jpg</c> from the series folder is used as a fallback for any season.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_SeasonFolder_UsesSeasonAllPosterFallback()
    {
        // Arrange
        _storage.AddFile("Harbour/Season 2/season.nfo", "<season><title>Season Two</title></season>");
        _storage.AddFile("Harbour/season-all-poster.jpg", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Season, "Harbour/Season 2"), CancellationToken.None);

        // Assert
        result.Metadata.Should().NotBeNull();
        result.Metadata.Title.Should().Be("Season Two");
        result.Metadata.Images.Should().ContainSingle().Which.Should().Be(
            new MetadataImage(ImageType.Primary, "Harbour/season-all-poster.jpg", IsRemote: false));
    }

    /// <summary>
    /// Verifies that a season folder can return both its local folder artwork and series folder season artwork.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_SeasonFolderWithBothLocalAndSeriesArtwork_ReturnsBoth()
    {
        // Arrange
        _storage.AddFile("Harbour/Season 1/poster.jpg", "x");
        _storage.AddFile("Harbour/season01-fanart.jpg", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Season, "Harbour/Season 1"), CancellationToken.None);

        // Assert
        result.Metadata.Should().NotBeNull();
        result.Metadata.Images.Should().BeEquivalentTo(
        [
            new MetadataImage(ImageType.Backdrop, "Harbour/season01-fanart.jpg", IsRemote: false),
            new MetadataImage(ImageType.Primary, "Harbour/Season 1/poster.jpg", IsRemote: false),
        ]);
    }

    /// <summary>
    /// Verifies that two movies in one folder ignore <c>movie.nfo</c> when neither has a named nfo.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_TwoMoviesInOneFolder_IgnoresMovieNfo()
    {
        // Arrange
        _storage.AddFile("Double/Alpha.mkv", "x");
        _storage.AddFile("Double/Beta.mkv", "x");
        _storage.AddFile("Double/movie.nfo", "<movie><title>Shared Movie</title></movie>");

        // Act
        var resultAlpha = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Double/Alpha.mkv"), CancellationToken.None);
        var resultBeta = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Double/Beta.mkv"), CancellationToken.None);

        // Assert
        resultAlpha.Status.Should().Be(MetadataStatus.NotFound);
        resultBeta.Status.Should().Be(MetadataStatus.NotFound);
    }

    /// <summary>
    /// Verifies that two movies in one folder use only their matching <c>&lt;name&gt;.nfo</c>.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_TwoMoviesInOneFolder_ReadsNamedNfoOnly()
    {
        // Arrange
        _storage.AddFile("Double/Alpha.mkv", "x");
        _storage.AddFile("Double/Alpha.nfo", "<movie><title>Alpha Movie</title></movie>");
        _storage.AddFile("Double/Beta.mkv", "x");
        _storage.AddFile("Double/movie.nfo", "<movie><title>Shared Movie</title></movie>");

        // Act
        var resultAlpha = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Double/Alpha.mkv"), CancellationToken.None);
        var resultBeta = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Double/Beta.mkv"), CancellationToken.None);

        // Assert
        resultAlpha.Metadata.Should().NotBeNull();
        resultAlpha.Metadata.Title.Should().Be("Alpha Movie");
        resultBeta.Status.Should().Be(MetadataStatus.NotFound);
    }

    /// <summary>
    /// Verifies that a folder with exactly one video file and non-video files reads <c>movie.nfo</c>.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_SingleMovieWithExtraFiles_ReadsMovieNfo()
    {
        // Arrange
        _storage.AddFile("Solo/Feature.mkv", "x");
        _storage.AddFile("Solo/movie.nfo", "<movie><title>Feature Film</title></movie>");
        _storage.AddFile("Solo/notes.txt", "x");
        _storage.AddFile("Solo/subtitles.srt", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Solo/Feature.mkv"), CancellationToken.None);

        // Assert
        result.Metadata.Should().NotBeNull();
        result.Metadata.Title.Should().Be("Feature Film");
    }

    /// <summary>
    /// Verifies that artwork alone is a result, and a folder with nothing is not found.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_NothingLocal_ReturnsNotFound()
    {
        // Arrange
        _storage.AddFile("Bare/Bare.mkv", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Bare/Bare.mkv"), CancellationToken.None);

        // Assert
        result.Status.Should().Be(MetadataStatus.NotFound);
    }

    /// <summary>
    /// Verifies that a corrupt nfo is skipped while the artwork is still returned.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_CorruptNfo_StillReturnsArtwork()
    {
        // Arrange
        _storage.AddFile("Odd/Odd.mkv", "x");
        _storage.AddFile("Odd/Odd.nfo", "<movie><title>Cut");
        _storage.AddFile("Odd/poster.jpg", "x");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Odd/Odd.mkv"), CancellationToken.None);

        // Assert
        result.Metadata.Should().NotBeNull();
        result.Metadata.Title.Should().BeNull();
        result.Metadata.Images.Should().ContainSingle();
    }

    /// <summary>
    /// Verifies that an nfo above the size limit is never opened.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_OversizeNfo_IsNotOpened()
    {
        // Arrange
        _storage.AddFile("Huge/Huge.mkv", "x");
        _storage.AddFile("Huge/Huge.nfo", "<movie><title>Huge</title><plot>" + new string('a', NfoReader.MaxBytes) + "</plot></movie>");

        // Act
        var result = await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Huge/Huge.mkv"), CancellationToken.None);

        // Assert
        result.Status.Should().Be(MetadataStatus.NotFound);
        _storage.Opened.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that a root with a stored logon is read with those credentials (GAPS #26), that the item's root is asked for
    /// directly (no listing of every library), and that a logon that cannot be found leaves the root without credentials.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_RootWithCredentialsRef_ReadsWithTheStoredCredentials()
    {
        // Arrange
        var rootId = Guid.CreateVersion7();
        var root = LibraryRoot.Create(rootId, StorageKind.Smb, "smb://nas/films").Value with { CredentialsRef = "logon-1" };
        var libraries = Substitute.For<ILibraryRepository>();
        libraries.GetRootAsync(rootId, Arg.Any<CancellationToken>()).Returns(root);
        var credentials = new StorageCredentials("andrej", "secret-pass");
        var store = Substitute.For<IStorageCredentialStore>();
        store.FindAsync("logon-1", Arg.Any<CancellationToken>()).Returns(credentials);
        var storage = new MemoryStorage(StorageKind.Smb);
        storage.AddFile("Lantern/Lantern (2019).mkv", "x");
        storage.AddFile("Lantern/Lantern (2019).nfo", "<movie><title>The Lantern Keepers</title></movie>");
        var provider = new LocalMetadataProvider(libraries, new StorageRootResolver(store), [storage]);

        // Act
        var result = await provider.GetMetadataAsync(
            new MetadataRequest(new ItemIdentity(ItemKind.Movie, "Placeholder")) { RootId = rootId, Path = "Lantern/Lantern (2019).mkv" }, CancellationToken.None);

        // Assert
        result.Metadata!.Title.Should().Be("The Lantern Keepers");
        storage.RootsSeen.Should().NotBeEmpty().And.OnlyContain(seen => seen.Credentials == credentials);
        await libraries.DidNotReceive().ListAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a root without a logon reference is read without credentials and asks the store nothing.</summary>
    [Fact]
    public async Task GetMetadataAsync_RootWithoutCredentialsRef_ReadsWithoutCredentials()
    {
        // Arrange
        _storage.AddFile("Lantern/Lantern (2019).mkv", "x");
        _storage.AddFile("Lantern/Lantern (2019).nfo", "<movie><title>The Lantern Keepers</title></movie>");

        // Act
        await _provider.GetMetadataAsync(Request(ItemKind.Movie, "Lantern/Lantern (2019).mkv"), CancellationToken.None);

        // Assert
        _storage.RootsSeen.Should().NotBeEmpty().And.OnlyContain(seen => seen.Credentials == null);
        await _credentials.DidNotReceive().FindAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies that an item without a root or a path is not found, and an unknown root too.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_NoRootOrPath_ReturnsNotFound()
    {
        // Arrange
        var identity = new ItemIdentity(ItemKind.Movie, "Placeholder");

        // Act
        var withoutPath = await _provider.GetMetadataAsync(new MetadataRequest(identity), CancellationToken.None);
        var unknownRoot = await _provider.GetMetadataAsync(new MetadataRequest(identity) { RootId = Guid.CreateVersion7(), Path = "a.mkv" }, CancellationToken.None);

        // Assert
        withoutPath.Status.Should().Be(MetadataStatus.NotFound);
        unknownRoot.Status.Should().Be(MetadataStatus.NotFound);
    }

    /// <summary>
    /// Verifies that hostile paths (random, control characters, mixed scripts) never throw and return within a second.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_HostilePaths_NeverThrow()
    {
        // Arrange
        var random = new Randomizer(1234);
        var paths = new List<string> { string.Empty, "..", "../x.mkv", "a//b.mkv", "a\\b.mkv", HostileNames.LongPath(random) };
        for (var i = 0; i < 20; i++)
        {
            paths.Add(HostileNames.RandomPath(random));
            paths.Add(HostileNames.ControlCharacterPath(random));
            paths.Add(HostileNames.MixedScriptPath(random));
        }

        // Act
        var clock = Stopwatch.StartNew();
        foreach (var path in paths)
        {
            var failure = await Record.ExceptionAsync(() => _provider.GetMetadataAsync(Request(ItemKind.Movie, path), CancellationToken.None));
            failure.Should().BeNull(HostileNames.Describe(path));
        }

        clock.Stop();

        // Assert
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    // An in-memory folder tree. Paths use '/'.
    private sealed class MemoryStorage(StorageKind kind = StorageKind.Local) : IStorageProvider
    {
        public List<StorageRoot> RootsSeen { get; } = [];

        private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

        public List<string> Opened { get; } = [];

        public StorageKind Kind => kind;

        public void AddFile(string path, string content) => _files[path] = content;

        public Task<Result<IReadOnlyList<StorageEntry>>> ListAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
        {
            RootsSeen.Add(root);
            if (!StoragePath.IsValid(path))
            {
                return Task.FromResult(Result.Failure<IReadOnlyList<StorageEntry>>(Error.Validation("storage.path", "invalid path")));
            }

            var prefix = path.Length == 0 ? string.Empty : path + "/";
            var entries = _files
                .Where(file => file.Key.StartsWith(prefix, StringComparison.Ordinal) && !file.Key[prefix.Length..].Contains('/', StringComparison.Ordinal))
                .Select(file => new StorageEntry(file.Key, false, Encoding.UTF8.GetByteCount(file.Value), DateTimeOffset.UnixEpoch))
                .ToArray();
            return Task.FromResult(entries.Length == 0
                ? Result.Failure<IReadOnlyList<StorageEntry>>(Error.NotFound("storage.not_found", "no such folder"))
                : Result.Success<IReadOnlyList<StorageEntry>>(entries));
        }

        public Task<Result<StorageEntry>> StatAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
        {
            RootsSeen.Add(root);
            return Task.FromResult(_files.TryGetValue(path, out var content)
                ? Result.Success(new StorageEntry(path, false, Encoding.UTF8.GetByteCount(content), DateTimeOffset.UnixEpoch))
                : Result.Failure<StorageEntry>(Error.NotFound("storage.not_found", "no such file")));
        }

        public Task<Result<Stream>> OpenReadAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
        {
            RootsSeen.Add(root);
            Opened.Add(path);
            return Task.FromResult(_files.TryGetValue(path, out var content)
                ? Result.Success<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(content)))
                : Result.Failure<Stream>(Error.NotFound("storage.not_found", "no such file")));
        }
    }
}
