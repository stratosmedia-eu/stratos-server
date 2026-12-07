// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Smb;
using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Smb;

/// <summary>
/// A class fixture: the real share a developer names in <c>STRATOS_TEST_SMB</c>
/// (<c>smb://host/share/folder</c>), read as guest, or with <c>STRATOS_TEST_SMB_USER</c> and
/// <c>STRATOS_TEST_SMB_PASSWORD</c>. Without the variable the tests are skipped (testing.md).
/// </summary>
/// <remarks>
/// The tests only read. The address belongs in the developer's own shell profile, never in the repository.
/// </remarks>
public sealed class SmbRealShareFixture : StorageContractFixture, IDisposable
{
    /// <summary>The environment variable with the location of the share.</summary>
    public const string LocationVariable = "STRATOS_TEST_SMB";

    /// <summary>The environment variable with the user name, for a share without guest access.</summary>
    public const string UserVariable = "STRATOS_TEST_SMB_USER";

    /// <summary>The environment variable with the password of that user.</summary>
    public const string PasswordVariable = "STRATOS_TEST_SMB_PASSWORD";

    private readonly SmbStorageProvider _provider = new(new SmbStorageOptions(), TimeProvider.System);
    private readonly string? _location = Environment.GetEnvironmentVariable(LocationVariable);

    /// <inheritdoc/>
    public override IStorageProvider Provider => _provider;

    /// <inheritdoc/>
    public override StorageRoot GetRoot()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(_location), $"Needs a real SMB share in {LocationVariable}; it is not set.");
        var credentials = Environment.GetEnvironmentVariable(UserVariable) is { Length: > 0 } user
            ? new StorageCredentials(user, Environment.GetEnvironmentVariable(PasswordVariable) ?? string.Empty)
            : null;
        return new(StorageKind.Smb, _location!, credentials);
    }

    /// <inheritdoc/>
    public override StorageRoot GetUnreachableRoot()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(_location), $"Needs a real SMB share in {LocationVariable}; it is not set.");
        return new(StorageKind.Smb, $"smb://127.0.0.1:{GetClosedPort()}/media");
    }

    /// <summary>Closes the provider's connections.</summary>
    public void Dispose() => _provider.Dispose();

    /// <summary>Finds a TCP port of this machine on which nothing listens.</summary>
    /// <returns>The port.</returns>
    internal static int GetClosedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
