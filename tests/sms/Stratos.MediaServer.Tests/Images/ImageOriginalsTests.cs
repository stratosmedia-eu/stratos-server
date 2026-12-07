// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Storage;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Images;

namespace Stratos.MediaServer.Tests.Images;

/// <summary>Downloads of outside artwork (VID-04): fetched once, kept in the cache directory, https only.</summary>
public sealed class ImageOriginalsTests : IDisposable
{
    private const string Url = "https://image.example/t/p/original/poster.jpg";

    private readonly string _cache = Path.Combine(Path.GetTempPath(), $"stratos-images-{Guid.NewGuid():N}");

    private readonly string _data = Path.Combine(Path.GetTempPath(), $"stratos-data-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_cache))
        {
            Directory.Delete(_cache, recursive: true);
        }

        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    /// <summary>Verifies that the first load downloads and caches, the second is served from the cache, and a refresh downloads again.</summary>
    [Fact]
    public async Task LoadAsync_RemoteImage_IsDownloadedOnceAndCached()
    {
        // Arrange
        var picture = SkiaImageProcessorTests.Picture(100, 150);
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(picture) });
        var originals = Create(handler);

        // Act
        var first = await originals.LoadAsync(ImageSource.Remote, null, Url, refresh: false, Cancel);
        var second = await originals.LoadAsync(ImageSource.Remote, null, Url, refresh: false, Cancel);
        var refreshed = await originals.LoadAsync(ImageSource.Remote, null, Url, refresh: true, Cancel);

        // Assert
        first.Value.Data.Should().Equal(picture);
        second.Value.Data.Should().Equal(picture);
        refreshed.IsSuccess.Should().BeTrue();
        handler.Calls.Should().Be(2, "the second load came from the cache directory");
        Directory.GetFiles(Path.Combine(_cache, "images", "remote")).Should().ContainSingle();
    }

    /// <summary>Verifies that a plain-http address, a failing server, and a non-image location are refused without any file being written.</summary>
    [Fact]
    public async Task LoadAsync_BadRemoteImages_AreRefused()
    {
        // Arrange
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var originals = Create(handler);

        // Act
        var plain = await originals.LoadAsync(ImageSource.Remote, null, "http://image.example/poster.jpg", refresh: false, Cancel);
        var missing = await originals.LoadAsync(ImageSource.Remote, null, Url, refresh: false, Cancel);
        var traversal = await originals.LoadAsync(ImageSource.Local, Guid.CreateVersion7(), "../secret.jpg", refresh: false, Cancel);

        // Assert
        plain.Error.Should().Be(ImageErrors.NotFound);
        missing.Error.Should().Be(ImageErrors.DownloadFailed);
        traversal.Error.Should().Be(ImageErrors.NotFound);
        handler.Calls.Should().Be(1, "only the https address was requested");
        Directory.Exists(Path.Combine(_cache, "images", "remote")).Should().BeFalse();
    }

    /// <summary>Verifies that an embedded image is read out of its media file by the reader for that kind of file, and that a file no reader knows has no image.</summary>
    [Fact]
    public async Task LoadAsync_EmbeddedImage_IsReadByTheReaderForTheFile()
    {
        // Arrange
        var picture = SkiaImageProcessorTests.Picture(60, 60);
        var root = LibraryRoot.Create(Guid.CreateVersion7(), Stratos.Sdk.Libraries.StorageKind.Local, "/music").Value;
        var library = Library.Create(Guid.CreateVersion7(), "Music", Stratos.Sdk.MediaType.Music, [root], "music", DateTimeOffset.UnixEpoch).Value;
        var libraries = Substitute.For<ILibraryRepository>();
        libraries.ListAsync(Arg.Any<CancellationToken>()).Returns([library]);
        var modified = new DateTimeOffset(2026, 10, 17, 8, 0, 0, TimeSpan.Zero);
        var provider = Substitute.For<IStorageProvider>();
        provider.Kind.Returns(Stratos.Sdk.Libraries.StorageKind.Local);
        provider.StatAsync(Arg.Any<StorageRoot>(), "Album/01.flac", Arg.Any<CancellationToken>())
            .Returns(new StorageEntry("Album/01.flac", false, 50_000_000, modified));
        provider.OpenReadAsync(Arg.Any<StorageRoot>(), "Album/01.flac", Arg.Any<CancellationToken>())
            .Returns(_ => Stratos.Core.Results.Result.Success<Stream>(new MemoryStream(new byte[16])));
        var reader = Substitute.For<IEmbeddedImageReader>();
        reader.CanRead(Arg.Is<string>(path => path.EndsWith(".flac", StringComparison.Ordinal))).Returns(true);
        reader.ReadAsync(Arg.Any<Stream>(), "Album/01.flac", Arg.Any<CancellationToken>()).Returns(Stratos.Core.Results.Result.Success(picture));
        var originals = Create(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)), libraries, provider, reader);

        // Act
        var embedded = await originals.LoadAsync(ImageSource.Embedded, root.Id, "Album/01.flac", refresh: true, Cancel);
        var unknownKind = await originals.LoadAsync(ImageSource.Embedded, root.Id, "Album/notes.txt", refresh: true, Cancel);

        // Assert
        embedded.Value.Data.Should().Equal(picture);
        embedded.Value.SizeBytes.Should().Be(picture.Length, "only the picture counts, not the 50 MB file");
        embedded.Value.ModifiedAt.Should().Be(modified);
        unknownKind.Error.Should().Be(ImageErrors.NotFound);
    }

    /// <summary>Verifies that an uploaded collection picture is read back from the data directory, and that a location that is not one the server wrote is refused (no path traversal).</summary>
    [Fact]
    public async Task LoadAsync_UploadedImage_IsReadFromTheDataDirectoryOnly()
    {
        // Arrange
        var picture = SkiaImageProcessorTests.Picture(100, 150);
        var originals = Create(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        var uploads = new CollectionArtworkFiles(Options.Create(new StratosOptions { DataDir = _data }));
        var saved = await uploads.SaveAsync(Guid.CreateVersion7(), new MemoryStream(picture), Cancel);

        // Act
        var loaded = await originals.LoadAsync(ImageSource.Uploaded, null, saved.Value, refresh: true, Cancel);
        var traversal = await originals.LoadAsync(ImageSource.Uploaded, null, "../../../etc/passwd", refresh: true, Cancel);
        var missing = await originals.LoadAsync(ImageSource.Uploaded, null, new string('a', 32) + "/" + new string('b', 32) + ".jpg", refresh: true, Cancel);

        // Assert
        loaded.Value.Data.Should().Equal(picture);
        traversal.Error.Should().Be(ImageErrors.NotFound);
        missing.Error.Should().Be(ImageErrors.NotFound);
    }

    private ImageOriginals Create(StubHandler handler, ILibraryRepository? libraries = null, IStorageProvider? provider = null, IEmbeddedImageReader? reader = null)
    {
        var http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(ImageOriginals.HttpClientName).Returns(_ => new HttpClient(handler, disposeHandler: false));
        var options = Options.Create(new StratosOptions { CacheDir = _cache, DataDir = _data });
        return new ImageOriginals(
            libraries ?? Substitute.For<ILibraryRepository>(),
            new StorageRootResolver(Substitute.For<IStorageCredentialStore>()),
            [provider ?? Substitute.For<IStorageProvider>()],
            http,
            options,
            TimeProvider.System,
            reader is null ? [] : [reader],
            new CollectionArtworkFiles(options));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }
}
