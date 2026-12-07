// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Naming;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Scanning;

/// <summary>
/// Turns a video path into a movie, or into an episode with its season and series, using only the names in the path
/// (pure: no file-system access).
/// </summary>
/// <remarks>
/// <para>
/// What the library holds (<see cref="LibraryContent"/>) decides first. In a <b>Films</b> library nothing is an episode;
/// in a <b>Series</b> library nothing is a movie, and a file that is not an episode is left unresolved (not a film).
/// </para>
/// <para>
/// A path is an episode when the TV parser finds a season and an episode number (or an air date) and a series name.
/// Absolute numbering without any season ("Show - 105.mkv") is <b>not</b> taken for an episode in a Films library,
/// because it cannot be told from "Alien 3.mkv"; in a Series library it is an episode of season 1 (or of the season
/// folder). Episode 0 and season 0 are specials, and season 0 is called "Specials". The episode's title is its file
/// name until metadata replaces it.
/// </para>
/// </remarks>
internal sealed class VideoItemResolver : IItemResolver
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Video;

    /// <inheritdoc/>
    public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ValueTask.FromResult(Resolve(entry));
    }

    private static ItemResolution? Resolve(ScanEntry entry)
    {
        if (entry.Content is not { } content)
        {
            return null;
        }

        // Home videos (HOMEVID) are never films or episodes: each file is a home video, titled by its name and grouped
        // under the folder it is in, and no naming rule that would lead to a metadata lookup applies.
        if (content == LibraryContent.HomeVideos)
        {
            return ResolveHomeVideo(entry);
        }

        // A disc folder is named after the folder that holds it: "Movie (2010)/VIDEO_TS" is the movie "Movie (2010)".
        var path = entry.Path;
        var isDirectory = entry.IsDirectory;
        if (isDirectory)
        {
            if (!VideoScanner.IsDiscFolder(entry.Name))
            {
                return null;
            }

            var cut = path.LastIndexOf('/');
            if (cut <= 0)
            {
                return null;
            }

            path = path[..cut];
        }

        if (!isDirectory && content != LibraryContent.Films && TvPathParser.Parse(path) is { } episode && IsEpisode(episode, content))
        {
            // An episode whose series cannot be named ("S01E02.mkv" in the root) is not guessed at.
            return episode.SeriesName is { } seriesName ? ResolveEpisode(path, seriesName, episode) : null;
        }

        if (content == LibraryContent.Series || MovieNameParser.Parse(path, isDirectory) is not { } movie)
        {
            return null;
        }

        return new ItemResolution(new ItemIdentity(ItemKind.Movie, movie.Title) { Year = movie.Year, ExternalIds = movie.ExternalIds })
        {
            PartNumber = movie.PartNumber,
            VersionName = movie.VersionName,
            FolderTags = movie.GroupFolders,
        };
    }

    private static ItemResolution? ResolveHomeVideo(ScanEntry entry)
    {
        if (entry.IsDirectory || !VideoFileTypes.IsVideoFile(entry.Name))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(entry.Name).Trim();
        var segments = entry.Path.Split('/');
        var folder = segments.Length > 1 && Bounded(segments[^2].Trim()) is { Length: > 0 } folderName ? new ItemIdentity(ItemKind.HomeVideoFolder, folderName) : null;
        return new ItemResolution(new ItemIdentity(ItemKind.HomeVideo, Bounded(name.Length > 0 ? name : entry.Name)) { Parent = folder });

        static string Bounded(string value) => value.Length <= ItemIdentity.MaxTitleLength ? value : value[..ItemIdentity.MaxTitleLength];
    }

    // Only a season (S01E02, 1x02, a season folder) or an air date makes an episode, unless the library holds only
    // series. A bare number does not: the parser reads "Blade Runner 2049", "Alien 3" and "300" as absolute episode
    // numbers, and a wrongly made series is worse than a missed one. Episode 0 is a special (S01E00), not no episode.
    private static bool IsEpisode(ParsedTvEpisode episode, LibraryContent content) =>
        episode.AirDate is not null
        || (episode.EpisodeNumber is >= 0 && (episode.SeasonNumber is not null || content == LibraryContent.Series));

    private static ItemResolution ResolveEpisode(string path, string seriesName, ParsedTvEpisode episode)
    {
        var series = new ItemIdentity(ItemKind.Series, seriesName) { Year = episode.SeriesYear, ExternalIds = episode.SeriesExternalIds };
        var seasonNumber = episode.SeasonNumber ?? episode.AirDate?.Year ?? 1;
        var season = new ItemIdentity(ItemKind.Season, seasonNumber == 0 ? "Specials" : $"Season {seasonNumber}")
        {
            IndexNumber = seasonNumber,
            Parent = series,
        };
        var fileName = path[(path.LastIndexOf('/') + 1)..];
        var title = Path.GetFileNameWithoutExtension(fileName);
        return new ItemResolution(new ItemIdentity(ItemKind.Episode, title.Length > 0 ? title : fileName)
        {
            IndexNumber = episode.EpisodeNumber,
            IndexNumberEnd = episode.EndingEpisodeNumber,
            Parent = season,
        })
        {
            FolderTags = episode.GroupFolders,
        };
    }
}
