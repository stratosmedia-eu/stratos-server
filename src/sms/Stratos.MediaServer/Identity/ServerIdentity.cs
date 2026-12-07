// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using NSec.Cryptography;
using Stratos.Core.Ids;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Identity;

/// <summary>
/// The identity of this server, kept in <c>{DataDir}/identity</c>: <c>server.id</c> (the identifier, plain
/// text, not secret) and <c>server.key</c> (the Ed25519 private key, encrypted with ASP.NET Core Data
/// Protection). Both are created on the first start and only read afterwards. The signing keys live in the key ring
/// <c>server.keyring</c> (<see cref="ServerKeyRing"/>, PQ-02), which starts from <c>server.key</c>; the identity signs
/// with the ring's active <see cref="KeyPurpose.Token"/> key.
/// </summary>
/// <remarks>
/// <para>
/// The private key exists in plain form only inside libsodium's guarded memory (the <see cref="Key"/>) and,
/// for a moment while it is written or read, in a buffer that is cleared afterwards. It cannot be exported
/// from this type, and nothing here logs or formats it.
/// </para>
/// <para>
/// A key file that cannot be read stops the start-up with a <see cref="ServerIdentityException"/>. The one
/// case in which a key is created next to an existing identifier is a data directory from before the
/// server had keys; that is logged as a warning.
/// </para>
/// </remarks>
internal sealed partial class ServerIdentity : IServerIdentity, IDisposable
{
    /// <summary>The name of the identity folder below the data directory.</summary>
    internal const string DirectoryName = "identity";

    /// <summary>The name of the encrypted private key file.</summary>
    internal const string KeyFileName = "server.key";

    /// <summary>The name of the file that holds the server identifier.</summary>
    internal const string IdFileName = "server.id";

    /// <summary>
    /// The Data Protection purpose of the key file. A payload protected for any other purpose, or by another
    /// key ring, does not decrypt.
    /// </summary>
    internal const string ProtectorPurpose = "Stratos.ServerIdentity.v1";

    private static readonly SignatureAlgorithm _algorithm = SignatureAlgorithm.Ed25519;

    private readonly ServerKeyRing _ring;
    private readonly Key _key;

    /// <summary>Loads the identity of this server, or creates it on the first start.</summary>
    /// <param name="options">The host options that hold the data directory.</param>
    /// <param name="protection">Encrypts and decrypts the key file.</param>
    /// <param name="ids">The generator for a new server identifier.</param>
    /// <param name="logger">The logger. It receives the identifier and the public key, never the private key.</param>
    /// <exception cref="ServerIdentityException">Thrown when the stored identity is incomplete or cannot be read.</exception>
    public ServerIdentity(
        IOptions<StratosOptions> options,
        IDataProtectionProvider protection,
        IIdGenerator ids,
        ILogger<ServerIdentity> logger)
    {
        var directory = Path.Combine(options.Value.DataDir, DirectoryName);
        var idPath = Path.Combine(directory, IdFileName);
        var keyPath = Path.Combine(directory, KeyFileName);
        var protector = protection.CreateProtector(ProtectorPurpose);

        PrivateStorage.EnsureDirectory(directory, logger);
        var hasId = File.Exists(idPath);
        var hasKey = File.Exists(keyPath);

        if (hasKey && !hasId)
        {
            throw new ServerIdentityException(
                $"The server identity is incomplete: '{keyPath}' exists but '{idPath}' is missing. Restore the folder '{directory}' "
                + "from a backup, or delete the whole folder to give this server a new identity (clients must then connect again).");
        }

        Id = hasId ? ReadId(idPath, directory) : CreateId(idPath, ids);
        if (hasKey)
        {
            PrivateStorage.RestrictFile(keyPath, logger);
        }
        else
        {
            CreateKeyFile(keyPath, protector);
        }

        // A new key is read back from the file too, so a file this server cannot read is found now and not at the next start.
        using (var firstKey = LoadKey(keyPath, directory, protector))
        {
            // The key ring (PQ-02) starts from server.key: same key, same public key, same key ID.
            _ring = ServerKeyRing.Open(directory, () => protector.Unprotect(File.ReadAllBytes(keyPath)), protection);
            var firstPublicKey = Base64Url.EncodeToString(firstKey.PublicKey.Export(KeyBlobFormat.RawPublicKey));
            if (!string.Equals(_ring.Entries[0].PublicKey, firstPublicKey, StringComparison.Ordinal))
            {
                _ring.Dispose();
                throw new ServerIdentityException(
                    $"The key ring in '{directory}' does not belong to its '{KeyFileName}': its first key is another one. Restore the "
                    + $"folder '{directory}' from one backup.");
            }
        }

        _key = _ring.GetActive(KeyPurpose.Token);
        PublicKey = Base64Url.EncodeToString(_key.PublicKey.Export(KeyBlobFormat.RawPublicKey));

        if (hasKey)
        {
            LogLoaded(logger, Id, PublicKey);
        }
        else if (hasId)
        {
            LogKeyCreatedForExistingId(logger, Id, PublicKey);
        }
        else
        {
            LogCreated(logger, Id, PublicKey);
        }
    }

    /// <inheritdoc/>
    public Guid Id { get; }

    /// <inheritdoc/>
    public string PublicKey { get; }

    /// <inheritdoc/>
    Key IServerIdentity.IdentityKey => _key;

    /// <inheritdoc/>
    public byte[] Sign(ReadOnlySpan<byte> data) => _algorithm.Sign(_key, data);

    /// <inheritdoc/>
    public bool Verify(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) =>
        signature.Length == _algorithm.SignatureSize && _algorithm.Verify(_key.PublicKey, data, signature);

    /// <inheritdoc/>
    public byte[] Sign(KeyPurpose purpose, ReadOnlySpan<byte> data) => _algorithm.Sign(_ring.GetActive(purpose), data);

    /// <inheritdoc/>
    public string KeyIdFor(KeyPurpose purpose) => ServerKeyRing.KeyIdOf(_ring.GetActive(purpose));

    /// <inheritdoc/>
    public bool Verify(string keyId, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        var entry = _ring.Entries.FirstOrDefault(candidate => string.Equals(candidate.KeyId, keyId, StringComparison.Ordinal));
        if (entry is null || signature.Length != _algorithm.SignatureSize
            || !NSec.Cryptography.PublicKey.TryImport(_algorithm, Base64Url.DecodeFromChars(entry.PublicKey), KeyBlobFormat.RawPublicKey, out var publicKey) || publicKey is null)
        {
            return false;
        }

        return _algorithm.Verify(publicKey, data, signature);
    }

    /// <summary>Gets the public part of every key in the server's key ring (PQ-02).</summary>
    internal IReadOnlyList<KeyRingEntry> KeyRing => _ring.Entries;

    /// <summary>Releases the private keys from memory.</summary>
    public void Dispose() => _ring.Dispose();

    private static Guid ReadId(string idPath, string directory) =>
        Guid.TryParseExact(File.ReadAllText(idPath).Trim(), "D", out var id) && id != Guid.Empty
            ? id
            : throw new ServerIdentityException(
                $"The server identifier in '{idPath}' is not readable. Restore the folder '{directory}' from a backup, "
                + "or delete the whole folder to give this server a new identity (clients must then connect again).");

    private static Guid CreateId(string idPath, IIdGenerator ids)
    {
        var id = ids.NewId();
        File.WriteAllText(idPath, id.ToString("D", CultureInfo.InvariantCulture));
        return id;
    }

    private static void CreateKeyFile(string keyPath, IDataProtector protector)
    {
        using var key = Key.Create(_algorithm, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport });
        var privateKey = key.Export(KeyBlobFormat.RawPrivateKey);
        try
        {
            PrivateStorage.WriteNewFile(keyPath, protector.Protect(privateKey));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(privateKey);
        }
    }

    private static Key LoadKey(string keyPath, string directory, IDataProtector protector)
    {
        const string Remedy =
            "Restore the data directory's 'identity' and 'keys' folders from the same backup. To give this server a new identity "
            + "instead, delete the folder '{0}' (clients must then connect again).";

        byte[] privateKey;
        try
        {
            privateKey = protector.Unprotect(File.ReadAllBytes(keyPath));
        }
        catch (CryptographicException exception)
        {
            throw new ServerIdentityException(
                $"The server identity key '{keyPath}' cannot be decrypted: the file is damaged, or the key ring it was encrypted with "
                + "is missing or was replaced. " + string.Format(CultureInfo.InvariantCulture, Remedy, directory),
                exception);
        }

        try
        {
            // The key that stays in memory cannot be exported again (the default export policy).
            return Key.TryImport(_algorithm, privateKey, KeyBlobFormat.RawPrivateKey, out var key) && key is not null
                ? key
                : throw new ServerIdentityException(
                    $"The server identity key '{keyPath}' does not hold an Ed25519 private key. "
                    + string.Format(CultureInfo.InvariantCulture, Remedy, directory));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(privateKey);
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Created the identity of this server: id {ServerId}, public key {PublicKey}.")]
    private static partial void LogCreated(ILogger logger, Guid serverId, string publicKey);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Loaded the identity of this server: id {ServerId}, public key {PublicKey}.")]
    private static partial void LogLoaded(ILogger logger, Guid serverId, string publicKey);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Server {ServerId} had no identity key; created one with public key {PublicKey}. This is expected once, on the first start after an upgrade. Otherwise the key file was lost, and clients that knew the old key must connect again.")]
    private static partial void LogKeyCreatedForExistingId(ILogger logger, Guid serverId, string publicKey);
}
