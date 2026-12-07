// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.People;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Metadata.Tmdb;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.People;

/// <summary>
/// The metadata phase for the cast and crew of films and series (VID-07): finds the title at TMDb through the metadata
/// providers, reads its credits, and stores the people with the item.
/// </summary>
/// <remarks>
/// An item that has people is not asked again (the people are replaced when the item is removed and added again, or by a
/// full re-fetch in the future). TMDb being unreachable, without a key, or not knowing the title ends the stage without a
/// result and without an error: the stage runs again on the next scan of the item. Home videos are never looked up (HOMEVID).
/// Episodes keep none: the cast row belongs to the film or the series.
/// </remarks>
/// <param name="providers">Every metadata provider; the ones for video are asked for the TMDb identifier.</param>
/// <param name="tmdb">Reads the credits.</param>
/// <param name="store">Keeps the people.</param>
internal sealed class VideoPeopleStage(IEnumerable<IMetadataProvider> providers, TmdbClient tmdb, IItemPeopleStore store) : IScanStage
{
    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingMetadata;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Video
            || library.Content == LibraryContent.HomeVideos
            || (item.Kind != ItemKind.Movie && item.Kind != ItemKind.Series)
            || tmdb.GetUnavailableReason() is not null
            || (await store.ListAsync(item.Id, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return Result.Success();
        }

        var id = item.ExternalIds.Get(ExternalIdProviders.Tmdb) ?? await FindIdAsync(item, cancellationToken).ConfigureAwait(false);
        if (!long.TryParse(id, out var tmdbId))
        {
            return Result.Success();
        }

        var path = $"{(item.Kind == ItemKind.Movie ? "movie" : "tv")}/{tmdbId}/credits?language={TmdbLanguage.Fallback}";
        var response = await tmdb.GetAsync<TmdbCredits>(path, cancellationToken).ConfigureAwait(false);
        if (response.Outcome != TmdbOutcome.Ok || response.Value is null)
        {
            return Result.Success();
        }

        var people = TmdbCreditsMapper.Map(item.Id, response.Value, tmdb.ImageBaseUrl);
        if (people.Count > 0)
        {
            await store.ReplaceAsync(item.Id, people, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    // The same lookup the images phase makes; the answer comes from the provider's cache.
    private async Task<string?> FindIdAsync(MediaItem item, CancellationToken cancellationToken)
    {
        var identity = new ItemIdentity(item.Kind, item.Title) { Year = item.Year, ExternalIds = new ExternalIdsDto(item.ExternalIds.Values) };
        var request = new MetadataRequest(identity) { RootId = item.RootId, Path = item.Path };
        foreach (var provider in providers.Where(each => each.Name == ExternalIdProviders.Tmdb && each.Supports(item.Kind)))
        {
            var answer = await provider.GetMetadataAsync(request, cancellationToken).ConfigureAwait(false);
            if (answer.IsFound && answer.Metadata.ExternalIds.Get(ExternalIdProviders.Tmdb) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
