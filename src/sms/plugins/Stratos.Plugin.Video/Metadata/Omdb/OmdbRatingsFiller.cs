// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.ExternalRatings;
using Stratos.Core.Results;

namespace Stratos.Plugin.Video.Metadata.Omdb;

/// <summary>
/// Fills the IMDb, Rotten Tomatoes (critics) and Metacritic ratings of one item with one OMDb call (VID-08.3b). A value that
/// fails validation is dropped alone; a source OMDb does not return keeps what is stored (the VID-07 rule). There is no
/// audience score from OMDb, so <c>rotten_tomatoes_audience</c> is never written here.
/// </summary>
/// <param name="client">The OMDb client.</param>
/// <param name="ratings">Stores the ratings.</param>
internal sealed class OmdbRatingsFiller(OmdbClient client, IExternalRatingStore ratings)
{
    /// <summary>Looks the title up and stores the ratings it has.</summary>
    /// <param name="itemId">The item the ratings belong to.</param>
    /// <param name="imdbId">The item's IMDb id.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success when the item was looked up (also when nothing was stored), or the client's error. Nothing is called without a key.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> FillAsync(Guid itemId, string imdbId, CancellationToken cancellationToken = default)
    {
        var looked = await client.LookupAsync(imdbId, cancellationToken).ConfigureAwait(false);
        if (!looked.IsSuccess)
        {
            return Result.Failure(looked.Error);
        }

        var title = looked.Value;
        var fresh = new List<ExternalRating>();
        Add(fresh, itemId, ExternalRatingSource.Imdb, title.ImdbRating, title.ImdbVotes);
        Add(fresh, itemId, ExternalRatingSource.RottenTomatoesCritics, title.RottenTomatoes, null);
        Add(fresh, itemId, ExternalRatingSource.Metacritic, title.Metascore, null);
        if (fresh.Count == 0)
        {
            return Result.Success();
        }

        var stored = await ratings.ListAsync(itemId, cancellationToken).ConfigureAwait(false);
        var kept = stored.Where(rating => fresh.TrueForAll(candidate => candidate.Source != rating.Source));
        await ratings.ReplaceAsync(itemId, [.. fresh, .. kept], cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private static void Add(List<ExternalRating> into, Guid itemId, ExternalRatingSource source, double? value, int? votes)
    {
        if (value is not { } number)
        {
            return;
        }

        var created = ExternalRating.Create(itemId, source, number, ExternalRatingSources.ScaleOf(source), votes);
        if (created.IsSuccess)
        {
            into.Add(created.Value);
        }
    }
}
