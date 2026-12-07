// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Storage;

/// <summary>Reads how much space a storage root has (LIB-10). One provider exists per <see cref="StorageKind"/>.</summary>
public interface IStorageSpaceProvider
{
    /// <summary>Gets the kind of storage this provider reads.</summary>
    StorageKind Kind { get; }

    /// <summary>Reads the free and total space of a root.</summary>
    /// <param name="root">The root.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The space, or <see cref="StorageErrors.SpaceUnavailable(string)"/> when the storage cannot say.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<StorageSpace>> GetSpaceAsync(StorageRoot root, CancellationToken cancellationToken = default);
}
