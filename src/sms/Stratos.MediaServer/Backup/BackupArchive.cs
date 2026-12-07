// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using NSec.Cryptography;
using Stratos.Core.Results;
using Stratos.MediaServer.Identity.Passwords;

namespace Stratos.MediaServer.Backup;

/// <summary>
/// The encrypted container of a backup (ADM-03, D-41): a passphrase goes through Argon2id with the server's password
/// parameters, and the content is sealed in 64 KiB chunks with ChaCha20-Poly1305. There is no unencrypted form.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout:</b> magic <c>STRATOSBK</c>, format byte (1), KDF byte (1 = Argon2id), AEAD byte (1 = ChaCha20-Poly1305),
/// memory (KiB) and passes as little-endian 32-bit numbers, a 16-byte salt; then chunks, each a 32-bit length and the
/// sealed bytes. The header is the associated data of every chunk, plus a last-chunk flag, so a changed header, a
/// reordered or dropped chunk and a cut-off end all fail the check. The nonce is the chunk number.
/// </para>
/// <para>The parameters are read back from the file (bounded), so raising the defaults later does not break old backups.</para>
/// </remarks>
internal static class BackupArchive
{
    /// <summary>The shortest passphrase accepted for a new backup.</summary>
    public const int MinPassphraseLength = 8;

    private const int ChunkBytes = 64 * 1024;
    private const int TagBytes = 16;
    private const int SaltBytes = 16;
    private const int MaxMemoryKib = 1024 * 1024;
    private const int MaxPasses = 20;
    private static readonly byte[] _magic = "STRATOSBK"u8.ToArray();
    private static readonly int _headerBytes = _magic.Length + 3 + 4 + 4 + SaltBytes;

    /// <summary>Seals a stream with a passphrase.</summary>
    /// <param name="plain">The content to protect, read to its end.</param>
    /// <param name="output">Receives the sealed backup.</param>
    /// <param name="passphrase">The passphrase the admin entered.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes with a failure when the passphrase is too weak.</returns>
    public static async Task<Result> EncryptAsync(Stream plain, Stream output, string passphrase, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plain);
        ArgumentNullException.ThrowIfNull(output);
        if (string.IsNullOrEmpty(passphrase) || passphrase.Length < MinPassphraseLength)
        {
            return Result.Failure(BackupErrors.PassphraseWeak);
        }

        var header = new byte[_headerBytes];
        _magic.CopyTo(header, 0);
        header[_magic.Length] = 1;
        header[_magic.Length + 1] = 1;
        header[_magic.Length + 2] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(_magic.Length + 3), Argon2idPasswordHasher.MemoryKib);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(_magic.Length + 7), Argon2idPasswordHasher.Passes);
        RandomNumberGenerator.Fill(header.AsSpan(_magic.Length + 11, SaltBytes));
        await output.WriteAsync(header, cancellationToken).ConfigureAwait(false);

        using var key = DeriveKey(passphrase, header);
        var buffer = new byte[ChunkBytes];
        var next = new byte[ChunkBytes];
        var read = await FillAsync(plain, buffer, cancellationToken).ConfigureAwait(false);
        for (ulong index = 0; ; index++)
        {
            // One chunk ahead, so the last one (also an empty one) is known when it is sealed.
            var nextRead = read == ChunkBytes ? await FillAsync(plain, next, cancellationToken).ConfigureAwait(false) : 0;
            var last = nextRead == 0;
            var sealedChunk = new byte[read + TagBytes];
            AeadAlgorithm.ChaCha20Poly1305.Encrypt(key, NonceFor(index), AssociatedData(header, last), buffer.AsSpan(0, read), sealedChunk);
            var length = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, sealedChunk.Length);
            await output.WriteAsync(length, cancellationToken).ConfigureAwait(false);
            await output.WriteAsync(sealedChunk, cancellationToken).ConfigureAwait(false);
            if (last)
            {
                return Result.Success();
            }

            (buffer, next) = (next, buffer);
            read = nextRead;
        }
    }

    /// <summary>Opens a sealed backup.</summary>
    /// <param name="input">The backup file.</param>
    /// <param name="plain">Receives the content. It may hold partial content when the result is a failure; discard it then.</param>
    /// <param name="passphrase">The passphrase the admin entered.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes with a failure for a foreign file, a wrong passphrase, or a damaged or cut-off file.</returns>
    public static async Task<Result> DecryptAsync(Stream input, Stream plain, string passphrase, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(plain);

        var header = new byte[_headerBytes];
        if (await FillAsync(input, header, cancellationToken).ConfigureAwait(false) != header.Length
            || !header.AsSpan(0, _magic.Length).SequenceEqual(_magic)
            || header[_magic.Length] != 1 || header[_magic.Length + 1] != 1 || header[_magic.Length + 2] != 1)
        {
            return Result.Failure(BackupErrors.NotABackup);
        }

        var memory = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(_magic.Length + 3));
        var passes = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(_magic.Length + 7));
        if (memory is < 1 or > MaxMemoryKib || passes is < 1 or > MaxPasses)
        {
            return Result.Failure(BackupErrors.NotABackup);
        }

        using var key = DeriveKey(passphrase ?? string.Empty, header);
        var length = new byte[4];
        for (ulong index = 0; ; index++)
        {
            if (await FillAsync(input, length, cancellationToken).ConfigureAwait(false) != 4)
            {
                return Result.Failure(BackupErrors.WrongPassphraseOrDamaged);
            }

            var size = BinaryPrimitives.ReadInt32LittleEndian(length);
            if (size is < TagBytes or > ChunkBytes + TagBytes)
            {
                return Result.Failure(BackupErrors.WrongPassphraseOrDamaged);
            }

            var sealedChunk = new byte[size];
            if (await FillAsync(input, sealedChunk, cancellationToken).ConfigureAwait(false) != size)
            {
                return Result.Failure(BackupErrors.WrongPassphraseOrDamaged);
            }

            // The chunk is the last one exactly when the file ends after it.
            var last = input.ReadByte() < 0;
            var opened = new byte[size - TagBytes];
            if (!AeadAlgorithm.ChaCha20Poly1305.Decrypt(key, NonceFor(index), AssociatedData(header, last), sealedChunk, opened))
            {
                return Result.Failure(BackupErrors.WrongPassphraseOrDamaged);
            }

            await plain.WriteAsync(opened, cancellationToken).ConfigureAwait(false);
            if (last)
            {
                return Result.Success();
            }

            input.Seek(-1, SeekOrigin.Current);
        }
    }

    private static Key DeriveKey(string passphrase, byte[] header)
    {
        var memory = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(_magic.Length + 3));
        var passes = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(_magic.Length + 7));
        var salt = header.AsSpan(_magic.Length + 11, SaltBytes).ToArray();
        var bytes = Encoding.UTF8.GetBytes(passphrase);
        try
        {
            var kdf = PasswordBasedKeyDerivationAlgorithm.Argon2id(new Argon2Parameters { DegreeOfParallelism = 1, MemorySize = memory, NumberOfPasses = passes });
            return Key.Import(AeadAlgorithm.ChaCha20Poly1305, kdf.DeriveBytes(bytes, salt, AeadAlgorithm.ChaCha20Poly1305.KeySize), KeyBlobFormat.RawSymmetricKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static byte[] NonceFor(ulong chunk)
    {
        var bytes = new byte[AeadAlgorithm.ChaCha20Poly1305.NonceSize];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(4), chunk);
        return bytes;
    }

    private static byte[] AssociatedData(byte[] header, bool last)
    {
        var data = new byte[header.Length + 1];
        header.CopyTo(data, 0);
        data[^1] = last ? (byte)1 : (byte)0;
        return data;
    }

    private static async Task<int> FillAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
