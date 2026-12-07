// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Collections;
using Stratos.Core.Libraries;
using Stratos.Plugin.Video.Metadata.Tmdb;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Collections;

/// <summary>
/// The TMDb collections of films as an <see cref="ICollectionSource"/> (COLL-02.2): the groups come from the identifiers
/// <see cref="TmdbCollectionStage"/> stored; a new collection takes its name, description and artwork from
/// <c>GET collection/{id}</c>.
/// </summary>
/// <param name="store">Groups the library's films by collection identifier.</param>
/// <param name="client">Asks TMDb.</param>
internal sealed class TmdbCollectionSource(ICollectionAutomationStore store, TmdbClient client) : ICollectionSource
{
    // The poster and backdrop sizes of TMDb's image server that suit a tile and a banner.
    private const string PosterSize = "w500";
    private const string BackdropSize = "w1280";

    /// <inheritdoc/>
    public string Kind => CollectionSource.TmdbCollection;

    /// <inheritdoc/>
    public bool Applies(Library library)
    {
        ArgumentNullException.ThrowIfNull(library);
        return library.MediaType == MediaType.Video && library.Content != LibraryContent.HomeVideos && library.Content != LibraryContent.Series;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<CollectionGroup>> ListGroupsAsync(Library library, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        return store.ListExternalIdGroupsAsync(library.Id, TmdbMapper.TmdbCollectionKey, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<CollectionDescription?> DescribeAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!long.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
        {
            return null;
        }

        var response = await client.GetAsync<TmdbCollection>($"collection/{id.ToString(CultureInfo.InvariantCulture)}?language={TmdbLanguage.Normalize(null)}", cancellationToken).ConfigureAwait(false);
        if (response.Outcome != TmdbOutcome.Ok || string.IsNullOrWhiteSpace(response.Value!.Name))
        {
            return null;
        }

        var collection = response.Value;
        return new CollectionDescription(
            collection.Name!.Trim(),
            string.IsNullOrWhiteSpace(collection.Overview) ? null : collection.Overview.Trim(),
            Image(PosterSize, collection.PosterPath),
            Image(BackdropSize, collection.BackdropPath));
    }

    // "/abc123.jpg" on TMDb's image server; anything else is not taken.
    private string? Image(string size, string? path) =>
        path is { Length: > 1 } && path[0] == '/' && path.Skip(1).All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-')
            ? $"{client.ImageBaseUrl}{size}{path}"
            : null;
}
