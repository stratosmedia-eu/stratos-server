// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Metadata.Tmdb;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Collections;

/// <summary>
/// The metadata phase for films in a library that creates collections automatically (COLL-02.2): asks the metadata providers for
/// the TMDb collection a film belongs to and keeps its identifier with the film's other external identifiers
/// (<see cref="TmdbMapper.TmdbCollectionKey"/>). <see cref="TmdbCollectionSource"/> turns them into collections when the scan is done.
/// </summary>
/// <remarks>
/// A film without a collection, a library without the switch, and TMDb being unreachable or without a key all end the stage
/// without a result: the stage runs again when the film changes or the library is scanned in full. The TMDb answer is the one
/// the images phase asks for next, so it comes from the provider's cache.
/// </remarks>
/// <param name="providers">Every metadata provider; the ones for video are asked.</param>
/// <param name="settings">The library's collection switches.</param>
/// <param name="items">Stores the film's external identifiers.</param>
internal sealed class TmdbCollectionStage(IEnumerable<IMetadataProvider> providers, ICollectionAutomationStore settings, IMediaItemRepository items) : IScanStage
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
            || item.Kind != ItemKind.Movie
            || item.ExternalIds.Get(TmdbMapper.TmdbCollectionKey) is not null
            || await settings.GetSettingsAsync(library.Id, cancellationToken).ConfigureAwait(false) is not { Automatic: true })
        {
            return Result.Success();
        }

        var identity = new ItemIdentity(item.Kind, item.Title) { Year = item.Year, ExternalIds = new ExternalIdsDto(item.ExternalIds.Values) };
        var request = new MetadataRequest(identity) { RootId = item.RootId, Path = item.Path };
        foreach (var provider in providers.Where(each => each.MediaType == MediaType.Video && each.Supports(item.Kind)).OrderBy(each => each.Priority))
        {
            var answer = await provider.GetMetadataAsync(request, cancellationToken).ConfigureAwait(false);
            if (answer.IsFound && answer.Metadata.ExternalIds.Get(TmdbMapper.TmdbCollectionKey) is { } collectionId)
            {
                var changed = item.WithExternalId(TmdbMapper.TmdbCollectionKey, collectionId);
                return changed.IsFailure ? Result.Success() : await items.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false);
            }
        }

        return Result.Success();
    }
}
