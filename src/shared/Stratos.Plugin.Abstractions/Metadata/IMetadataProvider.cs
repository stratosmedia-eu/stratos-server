// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Extensions;
using Stratos.Sdk;

namespace Stratos.Plugin.Abstractions.Metadata;

/// <summary>
/// A source of descriptions, artwork, and ratings for the items of one media type: an outside service
/// (queried with the user's own API key, DECISIONS.md D-08) or files that lie next to the media.
/// </summary>
/// <remarks>
/// <para>
/// Metadata providers are an extension point of every media type: the domain provider plugin ships the
/// standard ones, and any other plugin can add one. The server asks the providers that support an item's
/// kind in <see cref="IExtension.Priority"/> order and merges their answers (see <see cref="ItemMetadata"/>);
/// a source of local files therefore takes a lower number than a remote one.
/// </para>
/// <para>
/// A provider keeps to its service's terms itself: rate limits, caching periods, and attribution.
/// </para>
/// </remarks>
public interface IMetadataProvider : IExtension
{
    /// <summary>
    /// Gets the key of the source, lowercase: <c>tmdb</c>, <c>nfo</c>. For an outside service it is the key
    /// its identifiers have in external IDs (<see cref="Stratos.Sdk.Items.ExternalIdProviders"/>).
    /// </summary>
    string Name { get; }

    /// <summary>Gets the media type whose items this provider describes.</summary>
    MediaType MediaType { get; }

    /// <summary>Tells whether the provider can describe items of a kind.</summary>
    /// <param name="kind">The item kind.</param>
    /// <returns><c>true</c> when <see cref="GetMetadataAsync"/> is worth calling for such an item.</returns>
    bool Supports(ItemKind kind);

    /// <summary>Looks one item up at the source.</summary>
    /// <param name="request">Which item, and in which language.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// What the source knows, <see cref="MetadataStatus.NotFound"/>, or <see cref="MetadataStatus.Unavailable"/>
    /// when it could not be asked. None of the three is an error.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="cancellationToken"/> is canceled.
    /// </exception>
    Task<MetadataResult> GetMetadataAsync(MetadataRequest request, CancellationToken cancellationToken = default);
}
