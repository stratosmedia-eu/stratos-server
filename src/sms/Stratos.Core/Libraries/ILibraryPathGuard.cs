// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Libraries;

/// <summary>
/// The last check before the server reads a file from its own disk for a client (LIB-02.2, security.md "File System
/// Security"): every endpoint that serves a file, and every FFmpeg input, asks it first.
/// </summary>
/// <remarks>
/// <para>
/// The rule: the path is absolute, has no <c>.</c> or <c>..</c> segment (also not percent-encoded), and the file it
/// finally names, after every symbolic link on the way is followed, lies inside the final location of a local root of
/// some library. A link inside a library that points into another library's root is therefore fine; one that points
/// anywhere else (<c>/etc</c>, the data directory) is refused, even though the scanner lists it (LIB-03.0).
/// </para>
/// <para>
/// Roots on SMB shares are not files of this server and never pass: they are read through their storage provider.
/// </para>
/// </remarks>
public interface ILibraryPathGuard
{
    /// <summary>Tells whether the server may read a file for a client.</summary>
    /// <param name="path">The physical path on this server that is about to be read.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> only when the path exists and passes the rule above.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<bool> IsInsideLibraryAsync(string path, CancellationToken cancellationToken = default);
}
