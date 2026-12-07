// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Storage;

namespace Stratos.MediaEngine.Inputs;

/// <summary>
/// Turns a file of a root into what FFmpeg reads (DECISIONS.md D-11, NSRC-04): the file itself on a local root, a
/// loopback URL that the server serves from the storage provider on any other root (an SMB share).
/// </summary>
/// <remarks>
/// Probe and transcode code asks this for every file and never looks at the kind of root, so a file on a NAS needs no
/// mount and no special case.
/// </remarks>
public interface IMediaInputResolver
{
    /// <summary>The lifetime of a lease when the caller names none: long enough for a probe or a thumbnail.</summary>
    static readonly TimeSpan DefaultLifetime = TimeSpan.FromHours(1);

    /// <summary>The longest lifetime a lease can have.</summary>
    static readonly TimeSpan MaxLifetime = TimeSpan.FromHours(24);

    /// <summary>Resolves one file for one FFmpeg job.</summary>
    /// <param name="root">The root the file is on.</param>
    /// <param name="path">The file, relative to the root (<see cref="StoragePath"/>).</param>
    /// <param name="lifetime">
    /// How long the input stays readable at most, or <c>null</c> for <see cref="DefaultLifetime"/>. A job that runs
    /// longer (a transcode) names its own. Disposing the lease ends it earlier.
    /// </param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The lease, which the caller disposes when the job ends. Otherwise the provider's answer for the file:
    /// <see cref="StorageErrors.Offline(string)"/>, <see cref="StorageErrors.CredentialsRejected"/>,
    /// <see cref="StorageErrors.NotFound"/>, <see cref="StorageErrors.NotAFile"/>,
    /// <see cref="StorageErrors.AccessDenied"/>, or <see cref="StorageErrors.PathInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> or <paramref name="path"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="lifetime"/> is not positive or longer than <see cref="MaxLifetime"/>.
    /// </exception>
    /// <exception cref="ArgumentException">Thrown when no storage provider reads roots of the kind of <paramref name="root"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<MediaInputLease>> ResolveAsync(StorageRoot root, string path, TimeSpan? lifetime = null, CancellationToken cancellationToken = default);
}
