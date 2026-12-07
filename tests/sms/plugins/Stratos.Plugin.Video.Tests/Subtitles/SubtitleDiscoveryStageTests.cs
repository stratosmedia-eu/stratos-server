// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Core.Subtitles;
using Stratos.Plugin.Video.Subtitles;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Tests.Subtitles;

/// <summary>Tests for <see cref="SubtitleDiscoveryStage"/> over an in-memory share (SUB-01.1).</summary>
public sealed class SubtitleDiscoveryStageTests
{
    private static readonly Guid RootId = Guid.CreateVersion7();

    private readonly FakeShare _share = new();
    private readonly IExternalSubtitleStore _store = Substitute.For<IExternalSubtitleStore>();
    private readonly IDownloadedSubtitleFiles _downloads = Substitute.For<IDownloadedSubtitleFiles>();
    private readonly Library _library;
    private IReadOnlyList<ExternalSubtitle> _stored = [];

    /// <summary>Initializes the stage with one video library on the fake share.</summary>
    public SubtitleDiscoveryStageTests()
    {
        var root = LibraryRoot.Create(RootId, StorageKind.Smb, "smb://nas/filmovi").Value;
        _library = Library.Create(Guid.CreateVersion7(), "Filmovi", MediaType.Video, [root], VideoPlugin.PluginId, DateTimeOffset.UnixEpoch, content: LibraryContent.Films).Value;
        _store.ReplaceAsync(Arg.Any<Guid>(), Arg.Do<IReadOnlyList<ExternalSubtitle>>(list => _stored = list), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _downloads.ListAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<DownloadedSubtitleFile>>([]));
    }

    private SubtitleDiscoveryStage Stage() => new(new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), [_share], _downloads, _store);

    private MediaItem Item(string path) =>
        MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Movie, "Film", DateTimeOffset.UnixEpoch, rootId: RootId, path: path).Value;

    /// <summary>Verifies that sidecars next to the video and in a Subs folder are found on an SMB root, with language and flags, and others are not.</summary>
    [Fact]
    public async Task RunAsync_SidecarsNextToTheVideoAndInSubs_AreStored()
    {
        // Arrange
        _share.Add("Film/Film.mkv");
        _share.Add("Film/Film.hr.srt");
        _share.Add("Film/Film.en.forced.srt");
        _share.Add("Film/Subs/Film.de.ass");
        _share.Add("Film/Film.nfo");
        _share.Add("Film/Other.hr.srt");

        // Act
        var result = await Stage().RunAsync(_library, Item("Film/Film.mkv"), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _stored.Select(file => (file.Path, file.Codec, file.Language, file.IsForced)).Should().Equal(
            ("Film/Film.en.forced.srt", "subrip", "eng", true),
            ("Film/Film.hr.srt", "subrip", "hrv", false),
            ("Film/Subs/Film.de.ass", "ass", "ger", false));
    }

    /// <summary>Verifies that a subtitle of a longer-named video in the same folder is not taken, and a VobSub pair is listed once.</summary>
    [Fact]
    public async Task RunAsync_LongerNamedVideoAndVobSubPair_AreNotMixedUp()
    {
        // Arrange
        _share.Add("Movie.mkv");
        _share.Add("Movie 2.mkv");
        _share.Add("Movie.hr.srt");
        _share.Add("Movie 2.hr.srt");
        _share.Add("Movie.en.idx");
        _share.Add("Movie.en.sub");

        // Act
        await Stage().RunAsync(_library, Item("Movie.mkv"), TestContext.Current.CancellationToken);

        // Assert
        _stored.Select(file => (file.Path, file.Codec)).Should().Equal(("Movie.en.idx", "dvd_subtitle"), ("Movie.hr.srt", "subrip"));
    }

    /// <summary>Verifies that a share that cannot be reached fails the phase so it is retried, and a missing folder means no subtitles.</summary>
    [Fact]
    public async Task RunAsync_ShareOfflineOrFolderMissing_FailsOrStoresNothing()
    {
        // Arrange
        var item = Item("Gone/Film.mkv");

        // Act
        var missing = await Stage().RunAsync(_library, item, TestContext.Current.CancellationToken);
        _share.Offline = true;
        var offline = await Stage().RunAsync(_library, item, TestContext.Current.CancellationToken);

        // Assert
        missing.IsSuccess.Should().BeTrue();
        offline.IsFailure.Should().BeTrue();
        StorageErrors.IsOffline(offline.Error).Should().BeTrue();
    }

    /// <summary>
    /// Verifies that the downloads the server keeps for an item (its library could not be written) stay listed beside the
    /// files of the folder, with a path that cannot be taken for one below the root (BAB-02.2).
    /// </summary>
    [Fact]
    public async Task RunAsync_DownloadsKeptByTheServer_StayListed()
    {
        // Arrange
        _share.Add("Film/Film.mkv");
        _share.Add("Film/Subtitles/Film.eng.srt");
        var item = Item("Film/Film.mkv");
        var modified = new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
        _downloads.ListAsync(item.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<DownloadedSubtitleFile>>(
            [new("hrv.forced.2.srt", 42, modified)]));

        // Act
        var result = await Stage().RunAsync(_library, item, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _stored.Select(file => (file.Path, file.Language, file.IsForced, file.SizeBytes)).Should().Equal(
            ("Film/Subtitles/Film.eng.srt", "eng", false, 10),
            ("\\hrv.forced.2.srt", "hrv", true, 42));
    }

    // A share as a flat list of file paths; folders exist when a file is below them.
    private sealed class FakeShare : IStorageProvider
    {
        private readonly List<string> _files = [];

        public bool Offline { get; set; }

        public StorageKind Kind => StorageKind.Smb;

        public void Add(string path) => _files.Add(path);

        public Task<Result<IReadOnlyList<StorageEntry>>> ListAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
        {
            if (Offline)
            {
                return Task.FromResult(Result.Failure<IReadOnlyList<StorageEntry>>(StorageErrors.Offline("share is down")));
            }

            var prefix = path.Length == 0 ? string.Empty : path + "/";
            var below = _files.Where(file => file.StartsWith(prefix, StringComparison.Ordinal)).Select(file => file[prefix.Length..]).ToArray();
            if (below.Length == 0)
            {
                return Task.FromResult(Result.Failure<IReadOnlyList<StorageEntry>>(Error.NotFound("storage.not_found", "no such folder")));
            }

            var entries = below
                .Select(rest => rest.Contains('/', StringComparison.Ordinal)
                    ? new StorageEntry(prefix + rest[..rest.IndexOf('/', StringComparison.Ordinal)], true, 0, DateTimeOffset.UnixEpoch)
                    : new StorageEntry(prefix + rest, false, 10, DateTimeOffset.UnixEpoch))
                .DistinctBy(entry => entry.Path)
                .ToArray();
            return Task.FromResult(Result.Success<IReadOnlyList<StorageEntry>>(entries));
        }

        public Task<Result<StorageEntry>> StatAsync(StorageRoot root, string path, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<Stream>> OpenReadAsync(StorageRoot root, string path, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    /// <summary>Verifies that a language-coded file without the video's name is taken for the only video of the folder, also in a Subs folder (OREQ-05).</summary>
    [Fact]
    public async Task RunAsync_LoneLanguageFileBesideSingleVideo_TakesItsLanguage()
    {
        // Arrange
        _share.Add("Film/Film.mkv");
        _share.Add("Film/en.srt");
        _share.Add("Film/Subs/fr.srt");
        _share.Add("Film/subs.srt");

        // Act
        await Stage().RunAsync(_library, Item("Film/Film.mkv"), TestContext.Current.CancellationToken);

        // Assert
        _stored.Select(file => (file.Path, file.Language)).Should().Equal(("Film/Subs/fr.srt", "fre"), ("Film/en.srt", "eng"));
    }

    /// <summary>Verifies that with two videos in the folder a lone-looking en.srt is left out, not guessed at (OREQ-05).</summary>
    [Fact]
    public async Task RunAsync_LoneLanguageFileBesideTwoVideos_IsNotAttached()
    {
        // Arrange
        _share.Add("A.mkv");
        _share.Add("B.mkv");
        _share.Add("en.srt");

        // Act
        await Stage().RunAsync(_library, Item("A.mkv"), TestContext.Current.CancellationToken);

        // Assert
        _stored.Should().BeEmpty();
    }
}
