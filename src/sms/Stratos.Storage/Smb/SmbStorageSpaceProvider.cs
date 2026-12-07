// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Storage.Smb;

/// <summary>
/// The space of an SMB share (LIB-10). Not read yet: the SMBLibrary call for the share's size is not verified, so every
/// share reports "n/a" until it is (the places list then shows no free or total space for SMB roots).
/// </summary>
public sealed class SmbStorageSpaceProvider : IStorageSpaceProvider
{
    /// <inheritdoc/>
    public StorageKind Kind => StorageKind.Smb;

    /// <inheritdoc/>
    public Task<Result<StorageSpace>> GetSpaceAsync(StorageRoot root, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(root);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<Result<StorageSpace>>(StorageErrors.SpaceUnavailable("Reading the space of a share is not built yet."));
    }
}
