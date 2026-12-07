// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.Naming;

/// <summary>A name with its tags taken out.</summary>
/// <param name="Name">The name without the tags, whitespace collapsed.</param>
/// <param name="ExternalIds">The ids from the tags (<c>tmdb</c>, <c>imdb</c>, <c>tvdb</c>), or <see cref="ExternalIdsDto.Empty"/>.</param>
/// <param name="Edition">The edition from an <c>{edition-…}</c> tag, or <c>null</c>.</param>
internal sealed record TaggedName(string Name, ExternalIdsDto ExternalIds, string? Edition);

/// <summary>
/// Reads the tags users put into folder and file names so a title is matched exactly:
/// <c>{tmdb-123}</c> and <c>{imdb-tt0133093}</c> (Plex and Radarr style), <c>[tmdbid-123]</c> and
/// <c>[imdbid=tt0133093]</c> (Jellyfin style), and <c>{edition-Director's Cut}</c>.
/// </summary>
internal static partial class NameTags
{
    /// <summary>Takes the id and edition tags out of a name.</summary>
    /// <param name="name">A file name without extension, or a folder name.</param>
    /// <returns>The name without tags, and what the tags said. A tag with a malformed id (<c>{imdb-123}</c>) is left in the name and ignored.</returns>
    public static TaggedName Extract(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        string? edition = null;

        var stripped = IdTag().Replace(name, match =>
        {
            var provider = match.Groups["provider"].Value.ToLowerInvariant();
            var id = match.Groups["id"].Value.ToLowerInvariant();
            var isValid = provider == ExternalIdProviders.Imdb
                ? id.StartsWith("tt", StringComparison.Ordinal) && id.Length > 2 && id.AsSpan(2).IndexOfAnyExceptInRange('0', '9') < 0
                : id.AsSpan().IndexOfAnyExceptInRange('0', '9') < 0;
            if (!isValid)
            {
                return match.Value;
            }

            ids.TryAdd(provider, id);
            return " ";
        });

        stripped = EditionTag().Replace(stripped, match =>
        {
            edition ??= match.Groups["edition"].Value.Trim();
            return " ";
        });

        var collapsed = Whitespace().Replace(stripped, " ").Trim();
        return new TaggedName(
            collapsed,
            ids.Count == 0 ? ExternalIdsDto.Empty : new ExternalIdsDto(ids),
            string.IsNullOrEmpty(edition) ? null : edition);
    }

    [GeneratedRegex(@"[\[{]\s*(?<provider>tmdb|imdb|tvdb)(?:id)?\s*[-=]\s*(?<id>[a-z0-9]+)\s*[\]}]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex IdTag();

    [GeneratedRegex(@"\{\s*edition\s*-\s*(?<edition>[^}]+)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex EditionTag();

    [GeneratedRegex(@"\s{2,}", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex Whitespace();
}
