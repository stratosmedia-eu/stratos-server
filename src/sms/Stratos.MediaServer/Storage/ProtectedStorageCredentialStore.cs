// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Stratos.Core.Ids;
using Stratos.Core.Storage;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Identity;

namespace Stratos.MediaServer.Storage;

/// <summary>
/// Keeps storage credentials as one file per reference in <c>{DataDir}/storage-credentials</c>, encrypted
/// with ASP.NET Core Data Protection (the key ring in <c>{DataDir}/keys</c> that also protects the server
/// identity). Never in <c>appsettings.json</c>, never in the database (security.md).
/// </summary>
/// <remarks>
/// <para>
/// A reference is a new UUIDv7 in its 32-digit form. It is the file name, so any other text is refused
/// before it reaches the file system.
/// </para>
/// <para>
/// Log messages name the reference only. A file that cannot be decrypted (the key ring was replaced, the
/// file is damaged) is reported as an error and answered like a missing one; the admin enters the
/// credentials again.
/// </para>
/// </remarks>
internal sealed partial class ProtectedStorageCredentialStore : IStorageCredentialStore
{
    /// <summary>The name of the folder below the data directory.</summary>
    internal const string DirectoryName = "storage-credentials";

    /// <summary>
    /// The Data Protection purpose of the files. A payload protected for any other purpose, or by another
    /// key ring, does not decrypt.
    /// </summary>
    internal const string ProtectorPurpose = "Stratos.StorageCredentials.v1";

    private readonly string _directory;
    private readonly IDataProtector _protector;
    private readonly IIdGenerator _ids;
    private readonly ILogger<ProtectedStorageCredentialStore> _logger;

    /// <summary>Creates the store. The folder is created with the first credentials.</summary>
    /// <param name="options">The host options that hold the data directory.</param>
    /// <param name="protection">Encrypts and decrypts the files.</param>
    /// <param name="ids">The generator for new references.</param>
    /// <param name="logger">The logger. It receives references, never credentials.</param>
    public ProtectedStorageCredentialStore(
        IOptions<StratosOptions> options,
        IDataProtectionProvider protection,
        IIdGenerator ids,
        ILogger<ProtectedStorageCredentialStore> logger)
    {
        _directory = Path.Combine(options.Value.DataDir, DirectoryName);
        _protector = protection.CreateProtector(ProtectorPurpose);
        _ids = ids;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<string> SaveAsync(StorageCredentials credentials, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        var reference = _ids.NewId().ToString("N");
        var plain = JsonSerializer.SerializeToUtf8Bytes(new Payload(credentials.UserName, credentials.Password, credentials.Domain));
        try
        {
            var encrypted = _protector.Protect(plain);
            await Task.Run(
                () =>
                {
                    PrivateStorage.EnsureDirectory(_directory, _logger);
                    PrivateStorage.WriteNewFile(GetPath(reference), encrypted);
                },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }

        LogSaved(_logger, reference);
        return reference;
    }

    /// <inheritdoc/>
    public async Task<StorageCredentials?> FindAsync(string reference, CancellationToken cancellationToken = default)
    {
        if (!IsReference(reference) || !File.Exists(GetPath(reference)))
        {
            return null;
        }

        var encrypted = await File.ReadAllBytesAsync(GetPath(reference), cancellationToken).ConfigureAwait(false);
        byte[] plain;
        try
        {
            plain = _protector.Unprotect(encrypted);
        }
        catch (CryptographicException)
        {
            // The exception is not logged: its text is of no use to the admin, and nothing of the payload should travel with it.
            LogUnreadable(_logger, reference);
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Payload>(plain) is { UserName.Length: > 0, Password: not null } payload
                ? new StorageCredentials(payload.UserName, payload.Password, payload.Domain)
                : null;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            LogUnreadable(_logger, reference);
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <inheritdoc/>
    public Task<bool> DeleteAsync(string reference, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsReference(reference) || !File.Exists(GetPath(reference)))
        {
            return Task.FromResult(false);
        }

        File.Delete(GetPath(reference));
        LogDeleted(_logger, reference);
        return Task.FromResult(true);
    }

    /// <summary>A reference is exactly what <see cref="SaveAsync"/> creates: 32 lower-case hexadecimal digits.</summary>
    private static bool IsReference(string? reference) =>
        reference is { Length: 32 } && reference.All(static digit => digit is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    private string GetPath(string reference) => Path.Combine(_directory, reference + ".bin");

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Stored storage credentials under the reference {Reference}.")]
    private static partial void LogSaved(ILogger logger, string reference);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Deleted the storage credentials with the reference {Reference}.")]
    private static partial void LogDeleted(ILogger logger, string reference);

    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "The storage credentials with the reference {Reference} cannot be decrypted: the file is damaged, or the key ring it was encrypted with is missing or was replaced. Enter the credentials of the affected library root again.")]
    private static partial void LogUnreadable(ILogger logger, string reference);

    /// <summary>The content of a file before encryption.</summary>
    private sealed record Payload(string UserName, string Password, string? Domain);
}
