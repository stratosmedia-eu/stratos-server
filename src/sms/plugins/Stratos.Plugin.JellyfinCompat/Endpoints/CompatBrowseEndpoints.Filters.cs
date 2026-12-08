// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Http;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Core.Music;
using Stratos.Plugin.JellyfinCompat.Browsing;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

internal static partial class CompatBrowseEndpoints
{
    private static async Task<BrowseQuery?> ResolveTitleFiltersAsync(IQueryCollection query, Guid profileId, IItemFacetQueries facets,
        IMusicCatalogQueries? music, CancellationToken cancellationToken)
    {
        var studios = await ResolveStudioFilterAsync(query, profileId, facets, cancellationToken);
        var people = BrowseRequest.IdList(query, "PersonIds");
        var ratings = BrowseRequest.PipeList(query, "OfficialRatings")
            .Where(rating => rating.Length <= ContentRating.MaxCertificationLength && !rating.Any(char.IsControl)).ToArray();
        var providerIds = BrowseRequest.PipeList(query, "AnyProviderIdEquals")
            .Select(BrowseProviderId.Parse).OfType<BrowseProviderId>().ToArray();
        if (studios is { Count: 0 }
            || (query.ContainsKey("PersonIds") && people.Count == 0)
            || (query.ContainsKey("OfficialRatings") && ratings.Length == 0)
            || (query.ContainsKey("AnyProviderIdEquals") && providerIds.Length == 0)
            || BrowseRequest.NameFilter(query) is not { } nameFilter)
        {
            return null;
        }

        IReadOnlyList<string> genres = BrowseRequest.PipeList(query, "Genres");
        if (query.ContainsKey("GenreIds"))
        {
            var genreIds = BrowseRequest.IdList(query, "GenreIds");
            if (genreIds.Count == 0)
            {
                return null;
            }

            // Compat genre IDs are derived from the names of genres visible to this profile.
            var names = CompatGenres.NamesOf(genreIds, await facets.ListGenresAsync(profileId, null, [], cancellationToken));
            if (names.Count == 0)
            {
                return null;
            }

            genres = [.. genres, .. names];
        }

        IReadOnlyList<Guid> artistItems = [];
        if (query.ContainsKey("ArtistIds"))
        {
            var artistIds = BrowseRequest.IdList(query, "ArtistIds");
            if (artistIds.Count == 0 || music is null)
            {
                return null;
            }

            artistItems = await music.FindItemIdsByArtistsAsync(profileId, artistIds, cancellationToken);
            if (artistItems.Count == 0)
            {
                return null;
            }
        }

        return new BrowseQuery
        {
            ProfileId = profileId,
            NameFilter = nameFilter,
            Ids = artistItems,
            Genres = genres,
            Studios = studios ?? [],
            PersonIds = people,
            OfficialRatings = ratings,
            ProviderIds = providerIds,
        };
    }
}
