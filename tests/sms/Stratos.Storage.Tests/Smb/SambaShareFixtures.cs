// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Smb;

/// <summary>A class fixture: the Samba server's <c>guest</c> share, read without credentials.</summary>
/// <param name="samba">The server shared by the test assembly.</param>
public sealed class SambaGuestShare(SambaFixture samba) : StorageContractFixture
{
    /// <inheritdoc/>
    public override IStorageProvider Provider => samba.Provider;

    /// <inheritdoc/>
    public override StorageRoot GetRoot() => samba.GetRoot("guest");

    /// <inheritdoc/>
    public override StorageRoot GetUnreachableRoot()
    {
        samba.SkipWhenUnavailable();
        return new(StorageKind.Smb, $"smb://127.0.0.1:{SmbRealShareFixture.GetClosedPort()}/guest");
    }
}

/// <summary>A class fixture: the Samba server's <c>private</c> share, read with user name and password.</summary>
/// <param name="samba">The server shared by the test assembly.</param>
public sealed class SambaPrivateShare(SambaFixture samba) : StorageContractFixture
{
    /// <inheritdoc/>
    public override IStorageProvider Provider => samba.Provider;

    /// <inheritdoc/>
    public override StorageRoot GetRoot() => samba.GetRoot("private", samba.GetCredentials());

    /// <inheritdoc/>
    public override StorageRoot GetUnreachableRoot()
    {
        samba.SkipWhenUnavailable();
        return new(StorageKind.Smb, $"smb://127.0.0.1:{SmbRealShareFixture.GetClosedPort()}/private", samba.GetCredentials());
    }
}
