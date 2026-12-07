// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Identity;

namespace Stratos.MediaServer.Storage;

/// <summary>
/// Keeps the API keys of outside metadata providers as one file per provider in <c>{DataDir}/provider-keys</c>,
/// encrypted with ASP.NET Core Data Protection like the storage credentials. Never in <c>appsettings.json</c>,
/// never in the database (security.md).
/// </summary>
/// <remarks>
/// The provider identifier is the file name, so only lower-case letters, digits and hyphens are accepted. Log
/// messages name the provider, never the key. A file that cannot be decrypted is reported and answered like a
/// missing one; the admin enters the key again.
/// </remarks>
internal sealed partial class ProtectedProviderKeyStore : IProviderKeyStore
{
    /// <summary>The name of the folder below the data directory.</summary>
    internal const string DirectoryName = "provider-keys";

    /// <summary>The Data Protection purpose of the files; a payload protected for another purpose does not decrypt.</summary>
    internal const string ProtectorPurpose = "Stratos.ProviderKeys.v1";

    private readonly string _directory;
    private readonly IDataProtector _protector;
    private readonly ILogger<ProtectedProviderKeyStore> _logger;

    /// <summary>Creates the store. The folder is created with the first key.</summary>
    /// <param name="options">The host options that hold the data directory.</param>
    /// <param name="protection">Encrypts and decrypts the files.</param>
    /// <param name="logger">The logger. It receives provider names, never keys.</param>
    public ProtectedProviderKeyStore(IOptions<StratosOptions> options, IDataProtectionProvider protection, ILogger<ProtectedProviderKeyStore> logger)
    {
        _directory = Path.Combine(options.Value.DataDir, DirectoryName);
        _protector = protection.CreateProtector(ProtectorPurpose);
        _logger = logger;
    }

    /// <inheritdoc/>
    public bool Contains(string providerId) => IsProviderId(providerId) && File.Exists(GetPath(providerId));

    /// <inheritdoc/>
    public async Task<string?> FindAsync(string providerId, CancellationToken cancellationToken = default)
    {
        if (!Contains(providerId))
        {
            return null;
        }

        byte[] encrypted;
        try
        {
            encrypted = await File.ReadAllBytesAsync(GetPath(providerId), cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            return null;
        }

        byte[] plain;
        try
        {
            plain = _protector.Unprotect(encrypted);
        }
        catch (CryptographicException)
        {
            LogUnreadable(_logger, providerId);
            return null;
        }

        try
        {
            var key = Encoding.UTF8.GetString(plain);
            return key.Length > 0 ? key : null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <inheritdoc/>
    public async Task SaveAsync(string providerId, string apiKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        if (!IsProviderId(providerId))
        {
            throw new ArgumentException("A provider identifier has lower-case letters, digits and hyphens only.", nameof(providerId));
        }

        var plain = Encoding.UTF8.GetBytes(apiKey);
        try
        {
            var encrypted = _protector.Protect(plain);
            await Task.Run(
                () =>
                {
                    PrivateStorage.EnsureDirectory(_directory, _logger);
                    PrivateStorage.ReplaceFile(GetPath(providerId), encrypted);
                },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }

        LogSaved(_logger, providerId);
    }

    /// <inheritdoc/>
    public Task<bool> DeleteAsync(string providerId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Contains(providerId))
        {
            return Task.FromResult(false);
        }

        File.Delete(GetPath(providerId));
        LogDeleted(_logger, providerId);
        return Task.FromResult(true);
    }

    private static bool IsProviderId(string? providerId) =>
        providerId is { Length: > 0 and <= 32 } && providerId.All(static c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private string GetPath(string providerId) => Path.Combine(_directory, providerId + ".bin");

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Stored the API key of the metadata provider {Provider}.")]
    private static partial void LogSaved(ILogger logger, string provider);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Deleted the API key of the metadata provider {Provider}.")]
    private static partial void LogDeleted(ILogger logger, string provider);

    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "The stored API key of the metadata provider {Provider} cannot be decrypted: the file is damaged, or the key ring it was encrypted with is missing or was replaced. Enter the key again.")]
    private static partial void LogUnreadable(ILogger logger, string provider);
}
