// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Core.Subtitles;
using Stratos.Core.Subtitles.Commands;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Subtitles;

/// <summary>Where a downloaded subtitle goes (BAB-02.2).</summary>
public sealed class StoreDownloadedSubtitleHandlerTests
{
    private const string Video = "Alpha (2001)/Alpha (2001).mkv";

    private static readonly DateTimeOffset _written = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
    private static readonly byte[] _text = Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:02,000\nDobro jutro\n");

    private readonly IMediaItemRepository _items = Substitute.For<IMediaItemRepository>();
    private readonly ILibraryRepository _libraries = Substitute.For<ILibraryRepository>();
    private readonly IStorageProvider _provider = Substitute.For<IStorageProvider>();
    private readonly IStorageWriter _writer = Substitute.For<IStorageWriter>();
    private readonly IDownloadedSubtitleFiles _dataFiles = Substitute.For<IDownloadedSubtitleFiles>();
    private readonly IExternalSubtitleStore _subtitles = Substitute.For<IExternalSubtitleStore>();
    private readonly List<string> _writes = [];
    private IReadOnlyList<ExternalSubtitle> _listed = [];
    private MediaItem _item = null!;

    /// <summary>Initializes one film on a local root that can be written.</summary>
    public StoreDownloadedSubtitleHandlerTests()
    {
        _provider.Kind.Returns(StorageKind.Local);
        _writer.Kind.Returns(StorageKind.Local);
        UseLibrary(MediaType.Video, Video);
        Folder("Alpha (2001)", FileEntry(Video));
        _provider.StatAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Success(new StorageEntry(call.ArgAt<string>(1), false, _text.Length, _written)));
        _writer.WriteFileAsync(Arg.Any<StorageRoot>(), Arg.Do<string>(_writes.Add), Arg.Any<ReadOnlyMemory<byte>>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        _subtitles.ListAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ExternalSubtitle>>([]));
        _subtitles.ReplaceAsync(Arg.Any<Guid>(), Arg.Do<IReadOnlyList<ExternalSubtitle>>(list => _listed = list), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the place and the name: the <c>Subtitles</c> folder beside the video, the video's name, the language's code,
    /// and <c>forced</c>; the track is listed at once beside the ones the item had.
    /// </summary>
    /// <param name="language">The language the provider names.</param>
    /// <param name="forced">Whether the subtitle is forced.</param>
    /// <param name="format">The format.</param>
    /// <param name="expected">The expected file name.</param>
    [Theory]
    [InlineData("hr", false, "srt", "Alpha (2001).hrv.srt")]
    [InlineData("HRV", true, "SRT", "Alpha (2001).hrv.forced.srt")]
    [InlineData("pt-BR", false, "vtt", "Alpha (2001).por-br.vtt")]
    [InlineData("croatian", false, "ass", "Alpha (2001).hrv.ass")]
    public async Task HandleAsync_WritableLibrary_WritesIntoTheSubtitlesFolder(string language, bool forced, string format, string expected)
    {
        // Arrange
        var own = new ExternalSubtitle(_item.Id, "Alpha (2001)/Alpha (2001).en.srt", "subrip", "eng", null, false, false, false, 5, _written);
        _subtitles.ListAsync(_item.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ExternalSubtitle>>([own]));

        // Act
        var result = await Handler().HandleAsync(new StoreDownloadedSubtitle(_item.Id, language, forced, format, _text), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Code : null);
        _writes.Should().Equal($"Alpha (2001)/Subtitles/{expected}");
        result.Value.KeptInDataFolderBecause.Should().BeNull();
        result.Value.Subtitle.Path.Should().Be($"Alpha (2001)/Subtitles/{expected}");
        result.Value.Subtitle.IsForced.Should().Be(forced);
        result.Value.Subtitle.SizeBytes.Should().Be(_text.Length);
        result.Value.Subtitle.ModifiedAt.Should().Be(_written);
        _listed.Should().Equal(own, result.Value.Subtitle);
        _dataFiles.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>Verifies that a folder that is there is used as it is spelled, and that a video at the root's top gets the folder there.</summary>
    [Fact]
    public async Task HandleAsync_FolderSpelledOtherwiseOrVideoAtTheTop_UsesTheRightFolder()
    {
        // Arrange
        Folder("Alpha (2001)", FileEntry(Video), FolderEntry("Alpha (2001)/subtitles"));
        await Handler().HandleAsync(Command(), Cancel);
        UseLibrary(MediaType.Video, "Film.mp4");
        Folder(StoragePath.Root, FileEntry("Film.mp4"));

        // Act
        await Handler().HandleAsync(Command(), Cancel);

        // Assert
        _writes.Should().Equal("Alpha (2001)/subtitles/Alpha (2001).hrv.srt", "Subtitles/Film.hrv.srt");
    }

    /// <summary>Verifies that a file that is there is never replaced: the next one gets a number.</summary>
    [Fact]
    public async Task HandleAsync_NameTaken_NumbersTheNewFile()
    {
        // Arrange
        _writer.WriteFileAsync(
            Arg.Any<StorageRoot>(),
            Arg.Is<string>(path => path.EndsWith(".hrv.srt", StringComparison.Ordinal) || path.EndsWith(".2.srt", StringComparison.Ordinal)),
            Arg.Any<ReadOnlyMemory<byte>>(),
            false,
            Arg.Any<CancellationToken>()).Returns(Result.Failure(StorageErrors.AlreadyExists));

        // Act
        var result = await Handler().HandleAsync(Command(), Cancel);

        // Assert
        result.Value.Subtitle.Path.Should().Be("Alpha (2001)/Subtitles/Alpha (2001).hrv.3.srt");
        result.Value.Subtitle.Language.Should().Be("hrv");
    }

    /// <summary>
    /// Verifies that the Subtitles folder is listed once and the next free number is written at once: one write, no probing.
    /// </summary>
    [Fact]
    public async Task HandleAsync_FolderListsTheTakenNames_WritesOnceUnderTheNextFreeNumber()
    {
        // Arrange
        Folder("Alpha (2001)", FileEntry(Video), FolderEntry("Alpha (2001)/Subtitles"));
        Folder(
            "Alpha (2001)/Subtitles",
            FileEntry("Alpha (2001)/Subtitles/Alpha (2001).hrv.srt"),
            FileEntry("Alpha (2001)/Subtitles/Alpha (2001).hrv.2.srt"),
            FileEntry("Alpha (2001)/Subtitles/Alpha (2001).hrv.4.srt"));

        // Act
        var result = await Handler().HandleAsync(Command(), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Code : null);
        _writes.Should().Equal("Alpha (2001)/Subtitles/Alpha (2001).hrv.3.srt");
    }

    /// <summary>Verifies that a video without a name of its own (only an extension) is refused before anything is written.</summary>
    [Fact]
    public async Task HandleAsync_VideoHasNoStem_IsRefusedBeforeAnyWrite()
    {
        // Arrange
        UseLibrary(MediaType.Video, ".mkv");
        Folder(StoragePath.Root, FileEntry(".mkv"));

        // Act
        var result = await Handler().HandleAsync(Command(), Cancel);

        // Assert
        result.Error.Should().Be(SubtitleErrors.NoVideo);
        _writes.Should().BeEmpty();
        _dataFiles.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that a file another program holds open is no reason to keep the subtitle in the data folder for good: the
    /// error comes back so the download can be tried again.
    /// </summary>
    [Fact]
    public async Task HandleAsync_FileInUse_FailsAndKeepsNothingElsewhere()
    {
        // Arrange
        _writer.WriteFileAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<ReadOnlyMemory<byte>>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Failure(StorageErrors.InUse));

        // Act
        var result = await Handler().HandleAsync(Command(), Cancel);

        // Assert
        result.Error.Should().Be(StorageErrors.InUse);
        _dataFiles.ReceivedCalls().Should().BeEmpty();
        _listed.Should().BeEmpty();
    }

    /// <summary>Verifies that a library with no free name left refuses the download instead of trying without end.</summary>
    [Fact]
    public async Task HandleAsync_EveryNameTaken_Refuses()
    {
        // Arrange
        _writer.WriteFileAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<ReadOnlyMemory<byte>>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Failure(StorageErrors.AlreadyExists));

        // Act
        var result = await Handler().HandleAsync(Command(), Cancel);

        // Assert
        result.Error.Should().Be(SubtitleErrors.TooManyCopies);
        _dataFiles.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>
    /// Verifies a read-only root: the file goes to the server's data folder under a name without the video's, the track
    /// points there, and the answer says why.
    /// </summary>
    /// <param name="withoutWriter">Whether there is no writer for the kind of root at all.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandleAsync_LibraryCannotBeWritten_KeepsTheFileAndSaysWhy(bool withoutWriter)
    {
        // Arrange
        _writer.WriteFileAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<ReadOnlyMemory<byte>>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Failure(StorageErrors.NotWritable));
        _dataFiles.WriteAsync(_item.Id, "hrv.forced.srt", Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<DownloadedSubtitleFile>(StorageErrors.AlreadyExists));
        _dataFiles.WriteAsync(_item.Id, "hrv.forced.2.srt", Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new DownloadedSubtitleFile("hrv.forced.2.srt", _text.Length, _written)));

        // Act
        var result = await Handler(withoutWriter ? [] : [_writer]).HandleAsync(Command(forced: true), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Code : null);
        result.Value.Subtitle.Path.Should().Be("\\hrv.forced.2.srt");
        result.Value.Subtitle.Language.Should().Be("hrv");
        result.Value.Subtitle.IsForced.Should().BeTrue();
        result.Value.KeptInDataFolderBecause.Should().Be(withoutWriter ? "The server cannot write to this kind of storage." : StorageErrors.NotWritable.Message);
        _listed.Should().Equal(result.Value.Subtitle);
    }

    /// <summary>Verifies that an unreachable share is an error: nothing is kept elsewhere, so the download can be tried again.</summary>
    [Fact]
    public async Task HandleAsync_ShareOffline_FailsAndStoresNothing()
    {
        // Arrange
        var offline = StorageErrors.Offline("The share is down.");
        _writer.WriteFileAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<ReadOnlyMemory<byte>>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Failure(offline));

        // Act
        var result = await Handler().HandleAsync(Command(), Cancel);

        // Assert
        result.Error.Should().Be(offline);
        _dataFiles.ReceivedCalls().Should().BeEmpty();
        _listed.Should().BeEmpty();
    }

    /// <summary>Verifies the checks of what a provider delivered: nothing is written for a bad language, format, or content.</summary>
    /// <param name="language">The language.</param>
    /// <param name="format">The format.</param>
    /// <param name="content">The content as text; a zero character marks a binary file.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData("zz-nonsense", "srt", "text", "subtitle.languageUnknown")]
    [InlineData("hr-Latn", "srt", "text", "subtitle.languageUnknown")]
    [InlineData("en-x-a-very-long-private-use-tag", "srt", "text", "subtitle.languageUnknown")]
    [InlineData("hr", "sub", "text", "subtitle.formatNotSupported")]
    [InlineData("hr", "../srt", "text", "subtitle.formatNotSupported")]
    [InlineData("hr", "srt", "", "subtitle.contentInvalid")]
    [InlineData("hr", "srt", "PK\0\0binary", "subtitle.contentInvalid")]
    public async Task HandleAsync_BadDownload_IsRefused(string language, string format, string content, string code)
    {
        // Act
        var result = await Handler().HandleAsync(new StoreDownloadedSubtitle(_item.Id, language, false, format, Encoding.UTF8.GetBytes(content)), Cancel);

        // Assert
        result.Error.Code.Should().Be(code);
        _writes.Should().BeEmpty();
    }

    /// <summary>Verifies the size limit, and that UTF-16 text with its byte order mark is text.</summary>
    [Fact]
    public async Task HandleAsync_TooLargeOrUtf16_RefusesOnlyTheLargeOne()
    {
        // Arrange
        var large = Enumerable.Repeat((byte)'a', StoreDownloadedSubtitleHandler.MaxBytes + 1).ToArray();
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("1\n00:00:01,000 --> 00:00:02,000\nDa\n")];

        // Act
        var refused = await Handler().HandleAsync(Command() with { Content = large }, Cancel);
        var kept = await Handler().HandleAsync(Command() with { Content = utf16 }, Cancel);

        // Assert
        refused.Error.Should().Be(SubtitleErrors.ContentInvalid);
        kept.IsSuccess.Should().BeTrue();
    }

    /// <summary>
    /// Verifies what cannot take a subtitle: an unknown item, a video that is a folder (a disc), and an item of another
    /// kind of library.
    /// </summary>
    [Fact]
    public async Task HandleAsync_NoVideoFile_IsRefused()
    {
        // Act
        var unknown = await Handler().HandleAsync(Command() with { ItemId = Guid.CreateVersion7() }, Cancel);
        Folder("Alpha (2001)", FolderEntry(Video));
        var disc = await Handler().HandleAsync(Command(), Cancel);
        UseLibrary(MediaType.Music, "Album/Song.flac");
        var music = await Handler().HandleAsync(Command(), Cancel);

        // Assert
        unknown.Error.Code.Should().Be(MediaItemErrors.NotFound(Guid.Empty).Code);
        disc.Error.Should().Be(SubtitleErrors.NoVideo);
        music.Error.Should().Be(SubtitleErrors.NoVideo);
        _writes.Should().BeEmpty();
    }

    private static StorageEntry FileEntry(string path) => new(path, false, 1000, _written);

    private static StorageEntry FolderEntry(string path) => new(path, true, 0, _written);

    private StoreDownloadedSubtitle Command(bool forced = false) => new(_item.Id, "hr", forced, "srt", _text);

    private void Folder(string path, params StorageEntry[] entries) =>
        _provider.ListAsync(Arg.Any<StorageRoot>(), path, Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<StorageEntry>>(entries));

    private void UseLibrary(MediaType type, string path)
    {
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media").Value;
        LibraryContent? content = type == MediaType.Video ? LibraryContent.Films : null;
        var library = Library.Create(Guid.CreateVersion7(), "Library", type, [root], "plugin", DateTimeOffset.UnixEpoch, content: content).Value;
        _item = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Movie, "Alpha", DateTimeOffset.UnixEpoch, rootId: root.Id, path: path).Value;
        _items.GetByIdAsync(_item.Id, Arg.Any<CancellationToken>()).Returns(_item);
        _libraries.GetByIdAsync(library.Id, Arg.Any<CancellationToken>()).Returns(library);
    }

    private StoreDownloadedSubtitleHandler Handler(IStorageWriter[]? writers = null) => new(
        _items, _libraries, new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), [_provider], writers ?? [_writer], _dataFiles, _subtitles,
        NullLogger<StoreDownloadedSubtitleHandler>.Instance);
}
