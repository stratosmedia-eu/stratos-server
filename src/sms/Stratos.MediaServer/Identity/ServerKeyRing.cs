// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using NSec.Cryptography;
using Stratos.Core.Store;

namespace Stratos.MediaServer.Identity;

/// <summary>
/// The server's signing keys (D-39, PQ-02): a list of keys, each with its algorithm, key ID and the purposes it is active
/// for, with exactly one active key per <see cref="KeyPurpose"/>. Kept in <c>{DataDir}/identity/server.keyring</c>.
/// </summary>
/// <remarks>
/// <para>
/// File format: one plain format byte (<see cref="FormatVersion"/>), then the Data Protection payload of the entries:
/// a count byte, and per key an algorithm byte (1 = Ed25519), a byte with one bit per active purpose, a length byte and
/// the raw private key. The private keys are never written in plain form; in memory they live in libsodium's guarded
/// keys, which cannot be exported, and every plain buffer is cleared after use.
/// </para>
/// <para>
/// A data directory from before the key ring has only <c>server.key</c>: its key becomes the first entry, active for
/// every purpose (same public key, same key ID). <c>server.key</c> stays as it is, so an older server still starts.
/// </para>
/// </remarks>
internal sealed class ServerKeyRing : IDisposable
{
    /// <summary>The name of the key ring file in the identity folder.</summary>
    internal const string FileName = "server.keyring";

    /// <summary>The format byte this version writes and reads.</summary>
    internal const byte FormatVersion = 1;

    /// <summary>The Data Protection purpose of the key ring payload.</summary>
    internal const string ProtectorPurpose = "Stratos.ServerKeyRing.v1";

    private const byte Ed25519Id = 1;
    private const int MaxKeys = 32;

    private static readonly SignatureAlgorithm _algorithm = SignatureAlgorithm.Ed25519;
    private static readonly KeyPurpose[] _purposes = Enum.GetValues<KeyPurpose>();

    private readonly List<(Key Key, HashSet<KeyPurpose> ActiveFor)> _keys;

    private ServerKeyRing(List<(Key Key, HashSet<KeyPurpose> ActiveFor)> keys) => _keys = keys;

    /// <summary>Gets the public part of every key, in the order they were added.</summary>
    public IReadOnlyList<KeyRingEntry> Entries =>
    [
        .. _keys.Select(entry => new KeyRingEntry(
            "EdDSA",
            KeyIdOf(entry.Key),
            Base64Url.EncodeToString(entry.Key.PublicKey.Export(KeyBlobFormat.RawPublicKey)),
            entry.ActiveFor.ToHashSet())),
    ];

    /// <summary>Gets the key that signs for a purpose.</summary>
    /// <param name="purpose">The purpose.</param>
    /// <returns>The active key; the ring always has one per purpose.</returns>
    public Key GetActive(KeyPurpose purpose) => _keys.Single(entry => entry.ActiveFor.Contains(purpose)).Key;

    /// <summary>Opens the key ring, creating it from the key of <c>server.key</c> when it does not exist yet.</summary>
    /// <param name="directory">The identity folder.</param>
    /// <param name="legacyKey">Reads the private key of <c>server.key</c>; called only when the ring is created. The caller clears the buffer.</param>
    /// <param name="protection">Encrypts and decrypts the payload.</param>
    /// <returns>The key ring.</returns>
    /// <exception cref="ServerIdentityException">Thrown when the file cannot be read or breaks the purpose rules.</exception>
    public static ServerKeyRing Open(string directory, Func<byte[]> legacyKey, IDataProtectionProvider protection)
    {
        var path = Path.Combine(directory, FileName);
        var protector = protection.CreateProtector(ProtectorPurpose);
        if (!File.Exists(path))
        {
            var privateKey = legacyKey();
            try
            {
                using var created = new ServerKeyRing([(Import(privateKey, path), [.. _purposes])]);
                created.Save(directory, protection, createNew: true);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(privateKey);
            }
        }

        return Read(path, protector);
    }

    /// <summary>Adds a new Ed25519 key that is active for nothing yet.</summary>
    /// <returns>The new key's entry.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the ring already holds the most keys it may.</exception>
    public KeyRingEntry AddKey()
    {
        if (_keys.Count >= MaxKeys)
        {
            throw new InvalidOperationException($"The key ring holds {MaxKeys} keys, the most it may.");
        }

        _keys.Add((Key.Create(_algorithm, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport }), []));
        return Entries[^1];
    }

    /// <summary>Makes a key the active one for a purpose; the key that was active for it stays in the ring, inactive for it.</summary>
    /// <param name="keyId">The key ID.</param>
    /// <param name="purpose">The purpose.</param>
    /// <returns><c>true</c> when the key exists; <c>false</c> when no key has that ID.</returns>
    public bool Activate(string keyId, KeyPurpose purpose)
    {
        var index = _keys.FindIndex(entry => string.Equals(KeyIdOf(entry.Key), keyId, StringComparison.Ordinal));
        if (index < 0)
        {
            return false;
        }

        foreach (var entry in _keys)
        {
            entry.ActiveFor.Remove(purpose);
        }

        _keys[index].ActiveFor.Add(purpose);
        return true;
    }

    /// <summary>Writes the key ring to its file, replacing the old one in one step.</summary>
    /// <param name="directory">The identity folder.</param>
    /// <param name="protection">Encrypts the payload.</param>
    public void Save(string directory, IDataProtectionProvider protection) => Save(directory, protection, createNew: false);

    /// <summary>Releases the private keys from memory.</summary>
    public void Dispose()
    {
        foreach (var entry in _keys)
        {
            entry.Key.Dispose();
        }
    }

    /// <summary>Computes the key ID of a key, the same rule as the access-token <c>kid</c> and the store keys.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The key ID.</returns>
    internal static string KeyIdOf(Key key) => CatalogKey.IdOf(key.PublicKey.Export(KeyBlobFormat.RawPublicKey));

    private void Save(string directory, IDataProtectionProvider protection, bool createNew)
    {
        CheckPurposes(_keys.Select(entry => entry.ActiveFor), Path.Combine(directory, FileName));
        var payload = new byte[1 + (_keys.Count * (3 + _algorithm.PrivateKeySize))];
        byte[]? protectedPayload = null;
        try
        {
            payload[0] = (byte)_keys.Count;
            var offset = 1;
            foreach (var (key, activeFor) in _keys)
            {
                payload[offset++] = Ed25519Id;
                payload[offset++] = (byte)activeFor.Aggregate(0, (mask, purpose) => mask | (1 << (int)purpose));
                payload[offset++] = (byte)_algorithm.PrivateKeySize;
                var privateKey = key.Export(KeyBlobFormat.RawPrivateKey);
                privateKey.CopyTo(payload, offset);
                CryptographicOperations.ZeroMemory(privateKey);
                offset += _algorithm.PrivateKeySize;
            }

            protectedPayload = protection.CreateProtector(ProtectorPurpose).Protect(payload);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }

        var file = new byte[1 + protectedPayload.Length];
        file[0] = FormatVersion;
        protectedPayload.CopyTo(file, 1);
        var path = Path.Combine(directory, FileName);
        if (createNew)
        {
            PrivateStorage.WriteNewFile(path, file);
        }
        else
        {
            PrivateStorage.ReplaceFile(path, file);
        }
    }

    private static ServerKeyRing Read(string path, IDataProtector protector)
    {
        var file = File.ReadAllBytes(path);
        if (file.Length < 2 || file[0] != FormatVersion)
        {
            throw Unreadable(path, file.Length == 0 ? "it is empty" : $"its format {file[0]} is not one this version reads");
        }

        byte[] payload;
        try
        {
            payload = protector.Unprotect(file.AsSpan(1).ToArray());
        }
        catch (CryptographicException exception)
        {
            throw new ServerIdentityException(
                $"The key ring '{path}' cannot be decrypted: the file is damaged, or the Data Protection key ring it was encrypted "
                + "with is missing or was replaced. Restore the data directory's 'identity' and 'keys' folders from the same backup.",
                exception);
        }

        var keys = new List<(Key Key, HashSet<KeyPurpose> ActiveFor)>();
        try
        {
            var count = payload.Length > 0 ? payload[0] : 0;
            var offset = 1;
            for (var i = 0; i < count; i++)
            {
                if (payload.Length < offset + 3 || payload[offset] != Ed25519Id || payload[offset + 2] != _algorithm.PrivateKeySize
                    || payload.Length < offset + 3 + _algorithm.PrivateKeySize)
                {
                    throw Unreadable(path, $"key {i + 1} is not an Ed25519 key");
                }

                var mask = payload[offset + 1];
                var activeFor = _purposes.Where(purpose => (mask & (1 << (int)purpose)) != 0).ToHashSet();
                keys.Add((Import(payload.AsSpan(offset + 3, _algorithm.PrivateKeySize), path), activeFor));
                offset += 3 + _algorithm.PrivateKeySize;
            }

            if (count == 0 || offset != payload.Length)
            {
                throw Unreadable(path, "its length does not match its keys");
            }

            CheckPurposes(keys.Select(entry => entry.ActiveFor), path);
            return new ServerKeyRing(keys);
        }
        catch
        {
            foreach (var entry in keys)
            {
                entry.Key.Dispose();
            }

            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    private static void CheckPurposes(IEnumerable<HashSet<KeyPurpose>> activeSets, string path)
    {
        var sets = activeSets.ToArray();
        foreach (var purpose in _purposes)
        {
            var active = sets.Count(set => set.Contains(purpose));
            if (active != 1)
            {
                throw Unreadable(path, $"{active} keys are active for '{purpose}', where exactly one must be");
            }
        }
    }

    private static Key Import(ReadOnlySpan<byte> privateKey, string path) =>
        Key.TryImport(_algorithm, privateKey, KeyBlobFormat.RawPrivateKey, out var key, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport }) && key is not null
            ? key
            : throw Unreadable(path, "a key is not an Ed25519 private key");

    private static ServerIdentityException Unreadable(string path, string reason) => new(
        $"The key ring '{path}' is not readable: {reason}. Restore the data directory's 'identity' and 'keys' folders from the same backup.");
}
