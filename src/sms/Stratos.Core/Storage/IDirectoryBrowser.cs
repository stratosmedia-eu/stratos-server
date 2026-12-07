// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Server;

namespace Stratos.Core.Storage;

/// <summary>
/// Lists the folders of the server's own file system for the folder picker of SSM (LIB-02.3). For server admins only:
/// it shows any folder the server's account can read, not only library roots.
/// </summary>
public interface IDirectoryBrowser
{
    /// <summary>Lists the folders inside one folder.</summary>
    /// <param name="path">
    /// An absolute path of this server. <c>null</c> or empty for the top: <c>/</c>, or the drives on Windows.
    /// </param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The listing, or <see cref="Libraries.LibraryErrors.RootLocationInvalid"/> for a path that is not absolute here or
    /// has a <c>..</c> segment, <see cref="StorageErrors.NotFound"/>, <see cref="StorageErrors.NotADirectory"/>, or
    /// <see cref="StorageErrors.FolderAccessDenied"/>.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<DirectoryListingDto>> ListAsync(string? path, CancellationToken cancellationToken = default);
}
