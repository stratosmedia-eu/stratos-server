// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Migration.Plex;

/// <summary>
/// Matches Plex items to Stratos items (MIG-01.2): external ID, then season and episode numbers, then the file's path under
/// the mapped root, then the file name with its size. Pure: it reads two lists and decides.
/// </summary>
public static class PlexMatcher
{
    private static readonly string[] _providers = ["tmdb", "imdb", "tvdb"];

    /// <summary>Matches every item of the snapshot.</summary>
    /// <param name="items">The Plex items.</param>
    /// <param name="targets">The Stratos items.</param>
    /// <param name="mapping">The admin's folder mapping.</param>
    /// <returns>For each Plex item ID, how it matched and to which Stratos item (none when unmatched or ambiguous).</returns>
    public static IReadOnlyDictionary<long, PlexMatch> Match(IReadOnlyList<PlexItem> items, IReadOnlyList<ImportTargetItem> targets, PlexImportMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(mapping);

        var byId = targets.ToDictionary(target => target.Id);
        var index = new TargetIndex(targets, mapping);
        var plexById = items.ToDictionary(item => item.Id);
        var result = new Dictionary<long, PlexMatch>();

        foreach (var item in items.Where(item => item.Kind is PlexItemKind.Movie or PlexItemKind.Show))
        {
            result[item.Id] = MatchTopLevel(item, index);
        }

        foreach (var season in items.Where(item => item.Kind == PlexItemKind.Season))
        {
            result[season.Id] = MatchByNumbers(season, plexById, result, byId, index, Kinds.Season, target => target.IndexNumber == season.Index);
        }

        foreach (var episode in items.Where(item => item.Kind == PlexItemKind.Episode))
        {
            var seasonIndex = episode.ParentId is { } parent && plexById.TryGetValue(parent, out var plexSeason) ? plexSeason.Index : null;
            var byNumbers = seasonIndex is null || episode.Index is not { } number
                ? PlexMatch.Unmatched
                : MatchByNumbers(episode, plexById, result, byId, index, Kinds.Episode, target => target.IndexNumber <= number && number <= (target.IndexNumberEnd ?? target.IndexNumber));
            result[episode.Id] = byNumbers.Rule is PlexMatchRule.Numbers ? byNumbers : MatchByFile(episode, index, Kinds.Episode, null);
        }

        // A show or season that has no ID or number to go by is known through an episode that matched by file.
        foreach (var episode in items.Where(item => item.Kind == PlexItemKind.Episode && result[item.Id].Id is not null))
        {
            var season = byId[result[episode.Id].Id!.Value].ParentId is { } seasonId ? byId.GetValueOrDefault(seasonId) : null;
            var plexSeason = episode.ParentId is { } plexSeasonId ? plexById.GetValueOrDefault(plexSeasonId) : null;
            var plexShow = plexSeason?.ParentId is { } plexShowId ? plexById.GetValueOrDefault(plexShowId) : null;
            Derive(plexSeason, season?.Id, result);
            Derive(plexShow, season?.ParentId, result);
        }

        return result;
    }

    private static void Derive(PlexItem? parent, Guid? id, Dictionary<long, PlexMatch> result)
    {
        if (parent is not null && id is not null && result[parent.Id].Rule is PlexMatchRule.Unmatched)
        {
            result[parent.Id] = new PlexMatch(PlexMatchRule.ViaEpisode, id);
        }
    }

    private static PlexMatch MatchTopLevel(PlexItem item, TargetIndex index)
    {
        var kind = item.Kind == PlexItemKind.Movie ? Kinds.Movie : Kinds.Series;
        var byId = ExternalCandidates(item, index, kind);
        if (byId.Count == 1)
        {
            return new PlexMatch(PlexMatchRule.ExternalId, byId[0]);
        }

        // Several items share the ID (two versions of a film as two items): the file decides among them.
        return MatchByFile(item, index, kind, byId.Count > 1 ? byId : null);
    }

    private static List<Guid> ExternalCandidates(PlexItem item, TargetIndex index, string kind)
    {
        var found = new HashSet<Guid>();
        foreach (var provider in _providers)
        {
            if (item.ExternalIds.TryGetValue(provider, out var id) && index.ByExternalId.TryGetValue((kind, provider, id), out var ids))
            {
                found.UnionWith(ids);
            }
        }

        return [.. found];
    }

    private static PlexMatch MatchByNumbers(PlexItem item, Dictionary<long, PlexItem> plexById, Dictionary<long, PlexMatch> done, Dictionary<Guid, ImportTargetItem> byId, TargetIndex index, string kind, Func<ImportTargetItem, bool> numberFits)
    {
        if (item.ParentId is not { } parentId || !plexById.TryGetValue(parentId, out var plexParent))
        {
            return PlexMatch.Unmatched;
        }

        // An episode's parent is a season: that season's own match is the parent here; a season's parent is the show.
        if (!done.TryGetValue(plexParent.Id, out var parentMatch) || parentMatch.Id is not { } parent)
        {
            if (item.Kind != PlexItemKind.Episode || plexParent.ParentId is not { } showId || !done.TryGetValue(showId, out var showMatch) || showMatch.Id is not { } series)
            {
                return PlexMatch.Unmatched;
            }

            var seasons = index.ChildrenOf(series).Where(child => child.Kind == Kinds.Season && child.IndexNumber == plexParent.Index).ToList();
            var viaShow = seasons.SelectMany(season => index.ChildrenOf(season.Id)).Where(child => child.Kind == kind && numberFits(child)).ToList();
            return Single(viaShow, PlexMatchRule.Numbers);
        }

        var candidates = index.ChildrenOf(parent).Where(child => child.Kind == kind && numberFits(child)).ToList();
        return Single(candidates, PlexMatchRule.Numbers);
    }

    private static PlexMatch Single(List<ImportTargetItem> candidates, PlexMatchRule rule) => candidates.Count switch
    {
        0 => PlexMatch.Unmatched,
        1 => new PlexMatch(rule, candidates[0].Id),
        _ => new PlexMatch(PlexMatchRule.Ambiguous, null),
    };

    private static PlexMatch MatchByFile(PlexItem item, TargetIndex index, string kind, List<Guid>? among)
    {
        if (item.Files.Count == 0)
        {
            return among is { Count: > 1 } ? new PlexMatch(PlexMatchRule.Ambiguous, null) : PlexMatch.Unmatched;
        }

        var viaPath = new Dictionary<Guid, bool>();
        foreach (var file in item.Files)
        {
            if (index.Map(file.Path) is { } mapped && index.ByPath.TryGetValue(mapped, out var hits))
            {
                foreach (var hit in hits.Where(hit => hit.Kind == kind && (among is null || among.Contains(hit.Id))))
                {
                    viaPath[hit.Id] = viaPath.GetValueOrDefault(hit.Id) || hit.Files.Any(candidate => candidate.SizeBytes == file.SizeBytes && TargetIndex.Full(candidate) == mapped);
                }
            }
        }

        if (viaPath.Count > 0)
        {
            return Pick(viaPath);
        }

        var viaName = new Dictionary<Guid, bool>();
        foreach (var file in item.Files)
        {
            if (index.ByNameAndSize.TryGetValue((TargetIndex.FileName(file.Path), file.SizeBytes), out var hits))
            {
                foreach (var hit in hits.Where(hit => hit.Kind == kind && (among is null || among.Contains(hit.Id))))
                {
                    viaName[hit.Id] = true;
                }
            }
        }

        return viaName.Count switch
        {
            0 => among is { Count: > 1 } ? new PlexMatch(PlexMatchRule.Ambiguous, null) : PlexMatch.Unmatched,
            1 => new PlexMatch(PlexMatchRule.FileNameAndSize, viaName.Keys.Single()),
            _ => new PlexMatch(PlexMatchRule.Ambiguous, null),
        };
    }

    private static PlexMatch Pick(Dictionary<Guid, bool> viaPath)
    {
        if (viaPath.Count == 1)
        {
            var (id, sameSize) = viaPath.Single();
            return new PlexMatch(sameSize ? PlexMatchRule.PathAndSize : PlexMatchRule.Path, id);
        }

        var sized = viaPath.Where(pair => pair.Value).ToList();
        return sized.Count == 1 ? new PlexMatch(PlexMatchRule.PathAndSize, sized[0].Key) : new PlexMatch(PlexMatchRule.Ambiguous, null);
    }

    private static class Kinds
    {
        public const string Movie = "movie";
        public const string Series = "series";
        public const string Season = "season";
        public const string Episode = "episode";
    }

    private sealed class TargetIndex
    {
        private readonly List<PlexRootMapping> _roots;
        private readonly Dictionary<Guid, List<ImportTargetItem>> _children = [];

        public TargetIndex(IReadOnlyList<ImportTargetItem> targets, PlexImportMapping mapping)
        {
            _roots = [.. mapping.Roots.Select(root => new PlexRootMapping(Normalize(root.Plex), Normalize(root.Stratos))).OrderByDescending(root => root.Plex.Length)];
            foreach (var target in targets)
            {
                if (target.ParentId is { } parent)
                {
                    if (!_children.TryGetValue(parent, out var list))
                    {
                        _children[parent] = list = [];
                    }

                    list.Add(target);
                }

                foreach (var (provider, id) in target.ExternalIds)
                {
                    Add(ByExternalId, (target.Kind, provider, id), target.Id);
                }

                foreach (var file in target.Files)
                {
                    Add(ByPath, Full(file), target);
                    Add(ByNameAndSize, (FileName(file.Path), file.SizeBytes), target);
                }
            }
        }

        public Dictionary<(string Kind, string Provider, string Id), List<Guid>> ByExternalId { get; } = [];

        public Dictionary<string, List<ImportTargetItem>> ByPath { get; } = new(StringComparer.Ordinal);

        public Dictionary<(string Name, long Size), List<ImportTargetItem>> ByNameAndSize { get; } = [];

        public static string Full(ImportTargetFile file) => Normalize(file.RootLocation) + "/" + Normalize(file.Path);

        public static string FileName(string path)
        {
            var normalized = Normalize(path);
            return normalized[(normalized.LastIndexOf('/') + 1)..].ToUpperInvariant();
        }

        public List<ImportTargetItem> ChildrenOf(Guid id) => _children.GetValueOrDefault(id) ?? [];

        public string? Map(string plexPath)
        {
            var normalized = Normalize(plexPath);
            foreach (var root in _roots)
            {
                if (normalized.StartsWith(root.Plex + "/", StringComparison.Ordinal))
                {
                    return root.Stratos + normalized[root.Plex.Length..];
                }
            }

            return null;
        }

        private static string Normalize(string path) => path.Replace('\\', '/').TrimEnd('/');

        private static void Add<TKey, TValue>(Dictionary<TKey, List<TValue>> map, TKey key, TValue value)
            where TKey : notnull
        {
            if (!map.TryGetValue(key, out var list))
            {
                map[key] = list = [];
            }

            list.Add(value);
        }
    }
}

/// <summary>The outcome of matching one Plex item.</summary>
/// <param name="Rule">How it matched, or why it did not.</param>
/// <param name="Id">The Stratos item; <c>null</c> when unmatched or ambiguous.</param>
public sealed record PlexMatch(PlexMatchRule Rule, Guid? Id)
{
    /// <summary>Gets the outcome for an item nothing fits.</summary>
    public static PlexMatch Unmatched { get; } = new(PlexMatchRule.Unmatched, null);
}
