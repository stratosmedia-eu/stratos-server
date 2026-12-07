// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Plugin.Abstractions.Scanning;

/// <summary>
/// Tells what item a scan entry is: a movie, the second episode of a season, a track of an album.
/// </summary>
/// <remarks>
/// <para>
/// The resolver works from the entry alone (its path relative to the root, which includes the names of
/// the folders above it). It does not read the file, call a service, or look at the database: the same
/// entry always resolves the same way. Reading tags and fetching descriptions come later, in the metadata stage.
/// </para>
/// <para>
/// One resolver is active per media type. Implementations are registered by a domain provider plugin and
/// must be safe to call from several threads at once.
/// </para>
/// </remarks>
public interface IItemResolver
{
    /// <summary>Gets the media type whose libraries this resolver serves.</summary>
    MediaType MediaType { get; }

    /// <summary>Resolves one entry the scanner picked (<see cref="ScanDecision.Resolve"/>).</summary>
    /// <param name="entry">The file or folder to resolve.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The item the entry belongs to, or <c>null</c> when the resolver cannot tell. Such an entry stays out of
    /// the library and is reported as unresolved; it is not an error.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="cancellationToken"/> is canceled.
    /// </exception>
    ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default);
}
