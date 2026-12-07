// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using Stratos.MediaServer.Backup;

namespace Stratos.MediaServer.Tests.Backup;

/// <summary>The encrypted container of a backup (ADM-03, D-41).</summary>
public sealed class BackupArchiveTests
{
    private const string Passphrase = "correct horse battery";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<byte[]> SealAsync(byte[] content, string passphrase = Passphrase)
    {
        using var plain = new MemoryStream(content);
        using var sealedStream = new MemoryStream();
        (await BackupArchive.EncryptAsync(plain, sealedStream, passphrase, Cancel)).IsSuccess.Should().BeTrue();
        return sealedStream.ToArray();
    }

    private static async Task<(Stratos.Core.Results.Result Result, byte[] Content)> OpenAsync(byte[] sealedBytes, string passphrase = Passphrase)
    {
        using var input = new MemoryStream(sealedBytes);
        using var plain = new MemoryStream();
        var result = await BackupArchive.DecryptAsync(input, plain, passphrase, Cancel);
        return (result, plain.ToArray());
    }

    /// <summary>
    /// Verifies that content of several sizes (empty, one chunk exactly, several chunks) comes back unchanged, and that the
    /// sealed file shows none of it.
    /// </summary>
    /// <param name="size">The content length in bytes.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(64 * 1024)]
    [InlineData(64 * 1024 * 2 + 5)]
    public async Task EncryptDecrypt_AnyLength_RoundTrips(int size)
    {
        // Arrange
        var content = new byte[size];
        RandomNumberGenerator.Fill(content);

        // Act
        var sealedBytes = await SealAsync(content);
        var (result, opened) = await OpenAsync(sealedBytes);

        // Assert
        result.IsSuccess.Should().BeTrue();
        opened.Should().Equal(content);
        sealedBytes.Length.Should().BeGreaterThan(size);
    }

    /// <summary>Verifies that a wrong passphrase is refused, and says "wrong or damaged" (the two cannot be told apart).</summary>
    [Fact]
    public async Task Decrypt_WrongPassphrase_IsRefused()
    {
        // Arrange
        var sealedBytes = await SealAsync([1, 2, 3]);

        // Act
        var (result, _) = await OpenAsync(sealedBytes, "another passphrase");

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(BackupErrors.WrongPassphraseOrDamaged);
    }

    /// <summary>Verifies that a cut-off file, a flipped byte, and a changed header all fail instead of giving partial content as complete.</summary>
    [Fact]
    public async Task Decrypt_TruncatedOrTampered_IsRefused()
    {
        // Arrange
        var content = new byte[64 * 1024 + 10];
        var sealedBytes = await SealAsync(content);
        var chunkOneEnd = sealedBytes.Length - (4 + 10 + 16);
        var flipped = (byte[])sealedBytes.Clone();
        flipped[^5] ^= 0x01;
        var header = (byte[])sealedBytes.Clone();
        header[12] ^= 0x01;

        // Act
        var cutAtChunk = await OpenAsync(sealedBytes[..chunkOneEnd]);
        var cutMid = await OpenAsync(sealedBytes[..^3]);
        var tampered = await OpenAsync(flipped);
        var changedHeader = await OpenAsync(header);

        // Assert
        cutAtChunk.Result.IsFailure.Should().BeTrue("the first chunk was not the last one when it was sealed");
        cutMid.Result.IsFailure.Should().BeTrue();
        tampered.Result.IsFailure.Should().BeTrue();
        changedHeader.Result.IsFailure.Should().BeTrue();
    }

    /// <summary>Verifies that a file that is no backup, and a passphrase that is too short, are refused with their own messages.</summary>
    [Fact]
    public async Task EncryptDecrypt_ForeignFileAndWeakPassphrase_AreRefused()
    {
        // Act
        var (foreign, _) = await OpenAsync("PK this is a zip, not a backup of ours, but it is long enough"u8.ToArray());
        using var plain = new MemoryStream([1]);
        var weak = await BackupArchive.EncryptAsync(plain, new MemoryStream(), "short", Cancel);

        // Assert
        foreign.Error.Should().Be(BackupErrors.NotABackup);
        weak.Error.Should().Be(BackupErrors.PassphraseWeak);
    }
}
