// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Collections;
using Stratos.Core.Items.Images;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Images;

namespace Stratos.MediaServer.Tests.Images;

/// <summary>The files of uploaded collection pictures (COLL-05): kind by first bytes, size limit, content-named, pruned.</summary>
public sealed class CollectionArtworkFilesTests : IDisposable
{
    private readonly string _data = Path.Combine(Path.GetTempPath(), $"stratos-artwork-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    /// <summary>Verifies that JPEG, PNG and WebP bytes are accepted whatever the client calls them, stored under the collection and the content hash.</summary>
    [Fact]
    public async Task SaveAsync_ThreeKindsOfPicture_AreStoredByContent()
    {
        // Arrange
        var files = Create();
        var collection = Guid.CreateVersion7();
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2];
        byte[] webp = [0x52, 0x49, 0x46, 0x46, 4, 0, 0, 0, 0x57, 0x45, 0x42, 0x50, 1];

        // Act
        var a = await files.SaveAsync(collection, new MemoryStream(jpeg), Cancel);
        var b = await files.SaveAsync(collection, new MemoryStream(png), Cancel);
        var c = await files.SaveAsync(collection, new MemoryStream(webp), Cancel);
        var again = await files.SaveAsync(collection, new MemoryStream(jpeg), Cancel);

        // Assert
        a.Value.Should().StartWith(collection.ToString("N")).And.EndWith(".jpg");
        b.Value.Should().EndWith(".png");
        c.Value.Should().EndWith(".webp");
        again.Value.Should().Be(a.Value, "the same picture is the same file");
        File.Exists(files.PathOf(a.Value)).Should().BeTrue();
    }

    /// <summary>Verifies that text, an HTML page or a zip renamed to .jpg is refused by its first bytes.</summary>
    /// <param name="content">The uploaded text.</param>
    [Theory]
    [InlineData("<html><script>alert(1)</script></html>")]
    [InlineData("PK\u0003\u0004 not an image")]
    [InlineData("")]
    public async Task SaveAsync_NotAPicture_IsUnreadable(string content)
    {
        // Act
        var result = await Create().SaveAsync(Guid.CreateVersion7(), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content)), Cancel);

        // Assert
        result.Error.Should().Be(ImageErrors.Unreadable);
    }

    /// <summary>Verifies that a picture over 10 MB is refused.</summary>
    [Fact]
    public async Task SaveAsync_OverTenMegabytes_IsTooLarge()
    {
        // Arrange
        var big = new byte[ICollectionArtworkFiles.MaxBytes + 1];
        big[0] = 0xFF;
        big[1] = 0xD8;
        big[2] = 0xFF;

        // Act
        var result = await Create().SaveAsync(Guid.CreateVersion7(), new MemoryStream(big), Cancel);

        // Assert
        result.Error.Should().Be(ImageErrors.TooLarge);
    }

    /// <summary>Verifies that pruning keeps the named files, deletes the rest, and removes an empty folder.</summary>
    [Fact]
    public async Task PruneAsync_NamedFilesOnly_KeepsOnlyTheNamedFiles()
    {
        // Arrange
        var files = Create();
        var collection = Guid.CreateVersion7();
        var first = (await files.SaveAsync(collection, new MemoryStream([0xFF, 0xD8, 0xFF, 1]), Cancel)).Value;
        var second = (await files.SaveAsync(collection, new MemoryStream([0xFF, 0xD8, 0xFF, 2]), Cancel)).Value;

        // Act
        await files.PruneAsync(collection, [second], Cancel);
        var keptOne = File.Exists(files.PathOf(second));
        var firstGone = !File.Exists(files.PathOf(first));
        await files.PruneAsync(collection, [], Cancel);

        // Assert
        keptOne.Should().BeTrue();
        firstGone.Should().BeTrue();
        Directory.Exists(Path.Combine(files.Directory, collection.ToString("N"))).Should().BeFalse();
    }

    private CollectionArtworkFiles Create() => new(Options.Create(new StratosOptions { DataDir = _data }));
}
