// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Migration.Plex;

/// <summary>
/// The dry run of the Plex import (MIG-01.2): reads the Plex copy and the Stratos side, matches, and counts what an import
/// would do. It writes nothing anywhere.
/// </summary>
/// <param name="reader">Reads the Plex copy.</param>
/// <param name="targets">Reads the Stratos items and profiles.</param>
public sealed class PlexDryRun(IPlexSnapshotReader reader, IImportTargetQueries targets)
{
    /// <summary>Runs the dry run.</summary>
    /// <param name="databasePath">The copy of Plex's <c>library.db</c>.</param>
    /// <param name="mapping">The admin's mapping of folders and accounts.</param>
    /// <param name="cancellationToken">Token to cancel the run.</param>
    /// <returns>The report, or the reader's error.</returns>
    public async Task<Result<PlexDryRunReport>> RunAsync(string databasePath, PlexImportMapping mapping, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        var snapshot = await reader.ReadAsync(databasePath, cancellationToken).ConfigureAwait(false);
        if (snapshot.IsFailure)
        {
            return snapshot.Error;
        }

        var items = await targets.ListVideoItemsAsync(cancellationToken).ConfigureAwait(false);
        var profiles = (await targets.ListProfileIdsAsync(cancellationToken).ConfigureAwait(false)).ToHashSet();
        return Count(snapshot.Value, items, mapping with { Accounts = mapping.Accounts.Where(pair => profiles.Contains(pair.Value)).ToDictionary() });
    }

    /// <summary>Counts what an import of the snapshot would do.</summary>
    /// <param name="snapshot">The Plex data.</param>
    /// <param name="stratosItems">The Stratos items.</param>
    /// <param name="mapping">The mapping; accounts mapped to a profile that does not exist are already removed.</param>
    /// <returns>The report.</returns>
    public static PlexDryRunReport Count(PlexSnapshot snapshot, IReadOnlyList<ImportTargetItem> stratosItems, PlexImportMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var matches = PlexMatcher.Match(snapshot.Items, stratosItems, mapping);
        bool IsMatched(long id) => matches.TryGetValue(id, out var match) && match.Id is not null;

        var kinds = snapshot.Items.GroupBy(item => item.Kind).ToDictionary(
            group => group.Key,
            group =>
            {
                var outcomes = group.Select(item => matches[item.Id].Rule).ToList();
                var byRule = outcomes.Where(rule => rule is not (PlexMatchRule.Unmatched or PlexMatchRule.Ambiguous)).GroupBy(rule => rule).ToDictionary(g => g.Key, g => g.Count());
                return new PlexKindCounts(outcomes.Count, byRule, outcomes.Count(rule => rule == PlexMatchRule.Unmatched), outcomes.Count(rule => rule == PlexMatchRule.Ambiguous));
            });

        var files = snapshot.Items.SelectMany(item => item.Files).ToList();
        var mappedFiles = files.Count(file => mapping.Roots.Any(root => file.Path.Replace('\\', '/').StartsWith(root.Plex.Replace('\\', '/').TrimEnd('/') + "/", StringComparison.Ordinal)));

        return new PlexDryRunReport(
            kinds,
            CountWatchStates(snapshot, matches, mapping, out var accounts),
            accounts,
            CountMarkers(snapshot, IsMatched),
            CountGroups(snapshot.Collections.Select(c => c.MemberIds), IsMatched),
            CountGroups(snapshot.Playlists.Where(p => !p.IsSmart).Select(p => p.MemberIds), IsMatched),
            snapshot.Playlists.Count(p => p.IsSmart),
            CountPosters(snapshot),
            files.Count,
            mappedFiles);
    }

    private static PlexWatchCounts CountWatchStates(PlexSnapshot snapshot, IReadOnlyDictionary<long, PlexMatch> matches, PlexImportMapping mapping, out List<PlexAccountCounts> accounts)
    {
        var byGuid = snapshot.Items.ToLookup(item => item.ItemGuid, StringComparer.Ordinal);
        int withData = 0, forMatched = 0, apply = 0, unknown = 0, unmatched = 0, unmapped = 0, watched = 0, positions = 0, inProgress = 0, ratings = 0;
        var perAccount = new Dictionary<long, (int Rows, int Watched)>();
        foreach (var state in snapshot.WatchStates)
        {
            if (state.ViewCount <= 0 && state.ViewOffsetMs <= 0 && state.Rating is null)
            {
                continue;
            }

            withData++;
            var known = byGuid[state.ItemGuid].ToList();
            if (known.Count == 0)
            {
                unknown++;
                continue;
            }

            if (!known.Any(item => matches[item.Id].Id is not null))
            {
                unmatched++;
                continue;
            }

            forMatched++;
            if (!mapping.Accounts.ContainsKey(state.AccountId))
            {
                unmapped++;
                continue;
            }

            apply++;
            watched += state.ViewCount > 0 ? 1 : 0;
            positions += state.ViewOffsetMs > 0 ? 1 : 0;
            inProgress += state.ViewOffsetMs > 0 && state.ViewCount <= 0 ? 1 : 0;
            ratings += state.Rating is not null ? 1 : 0;
        }

        foreach (var state in snapshot.WatchStates.Where(s => s.ViewCount > 0 || s.ViewOffsetMs > 0 || s.Rating is not null))
        {
            var (rows, seen) = perAccount.GetValueOrDefault(state.AccountId);
            perAccount[state.AccountId] = (rows + 1, seen + (state.ViewCount > 0 ? 1 : 0));
        }

        accounts = [.. perAccount.Select(pair => new PlexAccountCounts(pair.Key, pair.Value.Rows, pair.Value.Watched, mapping.Accounts.ContainsKey(pair.Key)))];
        return new PlexWatchCounts(snapshot.WatchStates.Count, withData, forMatched, apply, unknown, unmatched, unmapped, watched, positions, inProgress, ratings);
    }

    private static PlexMarkerCounts CountMarkers(PlexSnapshot snapshot, Func<long, bool> isMatched) => new(
        snapshot.Markers.Count,
        snapshot.Markers.Count(marker => marker.Kind == "intro"),
        snapshot.Markers.Count(marker => marker.Kind == "credits"),
        snapshot.Markers.Count(marker => isMatched(marker.ItemId)));

    private static PlexGroupCounts CountGroups(IEnumerable<IReadOnlyList<long>> groups, Func<long, bool> isMatched)
    {
        var list = groups.ToList();
        var matched = list.Sum(members => members.Count(isMatched));
        return new PlexGroupCounts(list.Count, list.Sum(members => members.Count), matched, list.Count(members => members.All(isMatched)));
    }

    private static Dictionary<string, int> CountPosters(PlexSnapshot snapshot)
    {
        var posters = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var url in snapshot.Items.Select(item => item.PosterUrl).Concat(snapshot.Collections.Select(c => c.PosterUrl)).Where(url => !string.IsNullOrEmpty(url)))
        {
            var separator = url!.IndexOf("://", StringComparison.Ordinal);
            var scheme = separator > 0 ? url[..separator] : "other";
            posters[scheme] = posters.GetValueOrDefault(scheme) + 1;
        }

        return posters;
    }
}
