// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Storage.Local;

/// <summary>Reads the space of a local folder from the ready volume that holds it (LIB-10).</summary>
public sealed class LocalStorageSpaceProvider : IStorageSpaceProvider
{
    /// <inheritdoc/>
    public StorageKind Kind => StorageKind.Local;

    /// <inheritdoc/>
    public Task<Result<StorageSpace>> GetSpaceAsync(StorageRoot root, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(root);
        cancellationToken.ThrowIfCancellationRequested();

        var folder = Path.GetFullPath(root.Location);
        var volume = DriveInfo.GetDrives()
            .Where(drive => drive.IsReady && folder.StartsWith(drive.RootDirectory.FullName, StringComparison.Ordinal))
            .OrderByDescending(drive => drive.RootDirectory.FullName.Length)
            .FirstOrDefault();
        if (volume is null)
        {
            return Task.FromResult<Result<StorageSpace>>(StorageErrors.SpaceUnavailable("No ready volume holds the folder."));
        }

        return Task.FromResult<Result<StorageSpace>>(Result.Success(new StorageSpace(volume.AvailableFreeSpace, volume.TotalSize)));
    }
}
