// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Texts;
using Stratos.Core.People;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Core.Subtitles;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Playback;

namespace Stratos.Plugin.JellyfinCompat.Browsing;

/// <summary>
/// Turns Stratos read models into the items Jellyfin clients read (JFC-R4). Identifiers are the item's own UUIDs
/// (written without dashes by the JSON options). Durations are ticks of 100 ns.
/// </summary>
/// <param name="serverId">The server's id, written the way Jellyfin does.</param>
internal sealed class BaseItemMapper(string serverId)
{
    private const long TicksPerMillisecond = 10_000;

    private static readonly Dictionary<string, string> _providerNames = new(StringComparer.Ordinal)
    {
        ["tmdb"] = "Tmdb",
        ["imdb"] = "Imdb",
        ["tvdb"] = "Tvdb",
        ["anidb"] = "AniDB",
    };

    /// <summary>Converts milliseconds to Jellyfin ticks.</summary>
    /// <param name="milliseconds">The time in milliseconds.</param>
    /// <returns>The time in ticks.</returns>
    public static long ToTicks(long milliseconds) => checked(milliseconds * TicksPerMillisecond);

    /// <summary>The Jellyfin item type of a Stratos kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The compatible item type.</returns>
    public static string TypeOf(ItemKind kind) =>
        kind == ItemKind.Movie ? "Movie"
        : kind == ItemKind.Series ? "Series"
        : kind == ItemKind.Season ? "Season"
        : kind == ItemKind.Episode ? "Episode"
        : kind == ItemKind.Album ? "MusicAlbum"
        : kind == ItemKind.Track ? "Audio"
        : "Video";

    /// <summary>Maps the people of an item to Jellyfin's <c>People</c> list.</summary>
    /// <param name="people">The stored people.</param>
    /// <returns>One entry per cast member, using the same stored person UUID as the person page.</returns>
    public static IReadOnlyList<BaseItemPersonDto> MapPeople(IReadOnlyList<ItemPerson> people)
    {
        ArgumentNullException.ThrowIfNull(people);
        // Jellyfin's People field has always been actors, directors and writers; other crew stay out of it.
        return [.. people.Where(person => person.Kind != PersonKind.Crew && person.PersonId.HasValue).Select(person => new BaseItemPersonDto(
            person.Name,
            person.PersonId.GetValueOrDefault(),
            person.Role,
            person.Kind switch { PersonKind.Director => "Director", PersonKind.Writer => "Writer", _ => "Actor" }))];
    }

    /// <summary>Maps a visible person for the person list or item detail.</summary>
    /// <param name="person">The visible person.</param>
    /// <returns>The Jellyfin Person item.</returns>
    public BaseItemDto MapPerson(PersonSearchHit person) =>
        new(person.Id, person.Name, serverId, "Person") { SortName = person.Name };

    /// <summary>Maps an ancestor; albums in a track's chain are Jellyfin music folders.</summary>
    /// <param name="item">The ancestor.</param>
    /// <returns>The Jellyfin item summary.</returns>
    internal BaseItemDto MapAncestor(BrowseItem item)
    {
        var mapped = Map(item);
        return item.Kind == ItemKind.Album ? mapped with { Type = "MusicAlbum", IsFolder = true, DisplayPreferencesId = item.Id.ToString("N", CultureInfo.InvariantCulture) } : mapped;
    }

    /// <summary>Maps a library to a library view.</summary>
    /// <param name="view">The library.</param>
    /// <returns>The view; it always has a <see cref="BaseItemDto.DisplayPreferencesId"/>, which the Android TV app requires.</returns>
    public BaseItemDto MapView(BrowseView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var id = view.Id.ToString("N", CultureInfo.InvariantCulture);

        // The owner's setting decides (LIB-07): each video library has exactly one content type.
        var collectionType = view.MediaType switch
        {
            MediaType.Music => "music",
            MediaType.Video => view.Content == LibraryContent.Series ? "tvshows" : "movies",
            _ => null,
        };
        return new BaseItemDto(view.Id, view.Name, serverId, "CollectionFolder")
        {
            SortName = view.Name,
            CollectionType = collectionType,
            IsFolder = true,
            DisplayPreferencesId = id,
            DateCreated = view.CreatedAt,
            UserData = new UserItemDataDto(id, view.Id, 0, 0, false, false),
        };
    }

    /// <summary>Maps a collection to a Jellyfin <c>BoxSet</c> (COLL-04).</summary>
    /// <param name="collection">The collection.</param>
    /// <param name="images">The collection's artwork, or <c>null</c> for none; its <c>ItemId</c> is the collection's id.</param>
    /// <param name="parentId">The id of the "Collections" view the BoxSet is listed in.</param>
    /// <param name="detail">Whether the answer is for the collection's own page.</param>
    /// <returns>The BoxSet; <c>ChildCount</c> counts the titles the profile may see.</returns>
    public BaseItemDto MapCollection(CollectionDto collection, ItemImages? images, Guid parentId, bool detail = false)
    {
        ArgumentNullException.ThrowIfNull(collection);
        var id = collection.Id.ToString("N", CultureInfo.InvariantCulture);
        return new BaseItemDto(collection.Id, collection.Name, serverId, "BoxSet")
        {
            SortName = collection.SortName,
            IsFolder = true,
            ParentId = parentId,
            DisplayPreferencesId = id,
            ChildCount = collection.ItemCount,
            DateCreated = collection.DateCreated,
            LocationType = "Virtual",
            UserData = new UserItemDataDto(id, collection.Id, 0, 0, false, false),
            Genres = detail ? [] : null,
            Studios = detail ? [] : null,
            People = detail ? [] : null,
            ImageTags = ImageTagsOf(images, collection.Id),
            BackdropImageTags = images?.Backdrops(collection.Id).Select(image => image.Tag).ToArray() ?? [],
            ImageBlurHashes = BlurHashesOf(images, collection.Id),
            PrimaryImageAspectRatio = images?.Primary(collection.Id)?.AspectRatio,
        };
    }

    /// <summary>Maps the "Collections" view the apps list collections under (COLL-04).</summary>
    /// <param name="viewId">The view's id (<see cref="CollectionBrowser.ViewId"/>).</param>
    /// <returns>The view, collection type <c>boxsets</c>; it has a <see cref="BaseItemDto.DisplayPreferencesId"/> like every view.</returns>
    public BaseItemDto MapCollectionsView(Guid viewId)
    {
        var id = viewId.ToString("N", CultureInfo.InvariantCulture);
        return new BaseItemDto(viewId, "Collections", serverId, "CollectionFolder")
        {
            SortName = "Collections",
            CollectionType = "boxsets",
            IsFolder = true,
            DisplayPreferencesId = id,
            UserData = new UserItemDataDto(id, viewId, 0, 0, false, false),
        };
    }

    /// <summary>Maps an item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="detail">Whether the answer is for one item's page, which carries sources, streams and the empty lists a detail page reads.</param>
    /// <param name="withSources">Whether to include the playable files although <paramref name="detail"/> is not set (the client asked for them in <c>Fields</c>).</param>
    /// <param name="images">The images of the item and of its series, or <c>null</c> for none.</param>
    /// <param name="texts">The stored texts of the page's items by item id (CAPI-11), or <c>null</c> when the client did not ask for them.</param>
    /// <param name="withOriginalTitle">Whether the client requested the original title on a list.</param>
    /// <returns>The item.</returns>
    public BaseItemDto Map(BrowseItem item, bool detail = false, bool withSources = false, ItemImages? images = null, IReadOnlyDictionary<Guid, ItemTexts>? texts = null, bool withOriginalTitle = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        var isFolder = item.Kind == ItemKind.Series || item.Kind == ItemKind.Season || item.Kind == ItemKind.Album;
        var isPlayable = item.Kind == ItemKind.Movie || item.Kind == ItemKind.Episode || item.Kind == ItemKind.MoviePart;
        var id = item.Id.ToString("N", CultureInfo.InvariantCulture);
        var streams = item.Streams.Select(MapStream).ToArray();
        var text = texts?.GetValueOrDefault(item.Id);
        var sources = isPlayable && (detail || withSources) ? new[] { MapSource(item, id, streams) } : null;

        return new BaseItemDto(item.Id, item.Title, serverId, TypeOf(item.Kind))
        {
            MediaType = isPlayable ? "Video" : item.Kind == ItemKind.Track ? "Audio" : "Unknown",
            SortName = item.SortTitle,
            IsFolder = isFolder,
            ParentId = item.ParentId ?? item.LibraryId,
            DisplayPreferencesId = isFolder ? id : null,
            ChildCount = item.ChildCount,
            PartCount = item.MoviePartCount > 1 ? item.MoviePartCount : null,
            RunTimeTicks = item.DurationMs is { } duration ? ToTicks(duration) : null,
            ProductionYear = item.Year,
            IndexNumber = item.IndexNumber,
            IndexNumberEnd = item.IndexNumberEnd,
            ParentIndexNumber = item.ParentIndexNumber,
            SeriesName = item.SeriesTitle,
            SeriesId = item.SeriesId,
            SeasonId = item.SeasonId,
            SeasonName = item.SeasonTitle,
            DateCreated = item.DateAdded,
            OfficialRating = item.Certification,
            OriginalTitle = detail || withOriginalTitle ? text?.OriginalTitle : null,
            Overview = text?.Overview,
            Taglines = string.IsNullOrEmpty(text?.Tagline) ? null : [text.Tagline],
            CommunityRating = text?.CommunityRating is { } rating ? (float)rating : null,
            ProviderIds = item.ExternalIds.Count == 0 ? null : item.ExternalIds.ToDictionary(pair => ProviderName(pair.Key), pair => pair.Value, StringComparer.Ordinal),
            LocationType = isPlayable ? "FileSystem" : null,
            Container = item.Container,
            UserData = MapUserData(item, id),
            MediaSources = sources,
            MediaSourceCount = sources?.Length,
            MediaStreams = detail && isPlayable ? streams : null,
            Genres = text is not null ? text.Genres : detail ? [] : null,
            Studios = detail ? [] : null,
            People = detail ? [] : null,
            Chapters = detail && isPlayable ? [] : null,
            ImageTags = WithPlaceholder(ImageTagsOf(images, item.Id), item.Kind),
            BackdropImageTags = images?.Backdrops(item.Id).Select(image => image.Tag).ToArray() ?? [],
            ImageBlurHashes = BlurHashesOf(images, item.Id),
            PrimaryImageAspectRatio = images?.Primary(item.Id)?.AspectRatio,
            SeriesPrimaryImageTag = item.SeriesId is { } seriesId && item.Kind != ItemKind.Series ? images?.Primary(seriesId)?.Tag : null,
            ParentBackdropItemId = item.SeriesId is { } backdropSeries && item.Kind != ItemKind.Series && images?.Backdrops(backdropSeries).Count > 0 ? backdropSeries : null,
            ParentBackdropImageTags = item.SeriesId is { } tagSeries && item.Kind != ItemKind.Series && images?.Backdrops(tagSeries) is { Count: > 0 } parentBackdrops
                ? parentBackdrops.Select(image => image.Tag).ToArray()
                : null,
        };
    }

    // Tags by Jellyfin's type names. A film or series has "Primary"; an episode's still (our thumb) is its "Primary" as on Jellyfin.
    private static Dictionary<string, string> ImageTagsOf(ItemImages? images, Guid id)
    {
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        if (images is null)
        {
            return tags;
        }

        if (images.Primary(id) is { } primary)
        {
            tags["Primary"] = primary.Tag;
        }

        if (images.Of(id, ImageType.Thumb) is { } thumb)
        {
            tags["Thumb"] = thumb.Tag;
        }

        if (images.Of(id, ImageType.Logo) is { } logo)
        {
            tags["Logo"] = logo.Tag;
        }

        return tags;
    }

    // BRD-11.3: an item without a card picture gets the brand placeholder of its kind as its "Primary", like on the native API.
    private static Dictionary<string, string> WithPlaceholder(Dictionary<string, string> tags, ItemKind kind)
    {
        if (!tags.ContainsKey("Primary") && !tags.ContainsKey("Thumb") && ItemPlaceholders.NameOf(kind) is { } name)
        {
            tags["Primary"] = ItemPlaceholders.TagOf(name);
        }

        return tags;
    }

    private static Dictionary<string, IReadOnlyDictionary<string, string>> BlurHashesOf(ItemImages? images, Guid id)
    {
        var hashes = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        if (images is null)
        {
            return hashes;
        }

        void Add(string name, params ItemImage?[] found)
        {
            var present = found.OfType<ItemImage>().ToArray();
            if (present.Length > 0)
            {
                hashes[name] = present.DistinctBy(image => image.Tag).ToDictionary(image => image.Tag, image => image.BlurHash, StringComparer.Ordinal);
            }
        }

        Add("Primary", images.Primary(id));
        Add("Thumb", images.Of(id, ImageType.Thumb));
        Add("Logo", images.Of(id, ImageType.Logo));
        Add("Backdrop", [.. images.Backdrops(id)]);
        return hashes;
    }

    private static string ProviderName(string provider) =>
        _providerNames.TryGetValue(provider, out var name) ? name : string.Concat(char.ToUpperInvariant(provider[0]).ToString(), provider.AsSpan(1));

    private static UserItemDataDto MapUserData(BrowseItem item, string id)
    {
        var position = item.UserPositionMs ?? 0;
        return new UserItemDataDto(id, item.Id, ToTicks(position), item.UserPlayCount, item.UserIsFavorite, item.UserIsPlayed)
        {
            PlayedPercentage = !item.UserIsPlayed && position > 0 && item.DurationMs is > 0 ? Math.Min(100d, 100d * position / item.DurationMs.Value) : null,
            UnplayedItemCount = item.UnplayedCount,
            LastPlayedDate = item.UserLastPlayedAt,
            Likes = item.UserRatingHalves is { } halves ? (halves >= 7 ? true : halves <= 3 ? false : null) : null,
            Rating = item.UserRatingHalves,
        };
    }

    /// <summary>Maps the file of a movie or an episode to the one media source of its <c>PlaybackInfo</c> (JFC-04a).</summary>
    /// <param name="item">The item, loaded alone so that its streams are set.</param>
    /// <returns>The media source; its id is the item's.</returns>
    public static MediaSourceInfo MapSource(BrowseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return MapSource(item, item.Id.ToString("N", CultureInfo.InvariantCulture), item.Streams.Select(MapStream).ToArray());
    }

    private static MediaSourceInfo MapSource(BrowseItem item, string id, MediaStream[] streams) =>
        new(id, item.Title, streams)
        {
            Container = item.Container,
            Size = item.SizeBytes,
            RunTimeTicks = item.PlaybackDurationMs is { } duration ? ToTicks(duration) : null,
            Bitrate = item.SizeBytes is > 0 and var size && item.PlaybackDurationMs is > 0 and var length ? (int)Math.Min(int.MaxValue, size * 8_000 / length) : null,
            DefaultAudioStreamIndex = streams.Where(stream => stream.Type == "Audio").OrderByDescending(stream => stream.IsDefault).Select(stream => (int?)stream.Index).FirstOrDefault(),
        };

    private static MediaStream MapStream(MediaStreamDto stream)
    {
        var type = stream.Kind switch
        {
            MediaStreamKind.Video => "Video",
            MediaStreamKind.Audio => "Audio",
            _ => "Subtitle",
        };
        return new MediaStream(stream.Index, type, stream.Codec)
        {
            Language = stream.Language,
            Title = stream.Title,
            DisplayTitle = DisplayTitle(stream, type),
            Profile = stream.Profile,
            Level = stream.Level,
            BitRate = stream.Bitrate is { } bitrate ? (int)Math.Min(bitrate, int.MaxValue) : null,
            BitDepth = stream.BitDepth,
            Width = stream.Width,
            Height = stream.Height,
            AverageFrameRate = stream.FrameRate is { } rate ? (float)rate : null,
            RealFrameRate = stream.FrameRate is { } real ? (float)real : null,
            VideoRange = type == "Video" ? (stream.Hdr is null or HdrFormat.Sdr ? "SDR" : "HDR") : null,
            Channels = stream.Channels,
            SampleRate = stream.SampleRate,
            IsDefault = stream.IsDefault,
            IsForced = stream.IsForced,
            IsExternal = stream.IsExternal,
            IsHearingImpaired = stream.IsHearingImpaired,
            IsTextSubtitleStream = type == "Subtitle" ? !SubtitleCodecs.IsImage(stream.Codec) : null,
            SupportsExternalStream = type == "Subtitle" ? !SubtitleCodecs.IsImage(stream.Codec) : null,
        };
    }

    // What a client shows in its track picker, in the same shape Jellyfin uses ("1080p H264", "ENG AAC 5.1").
    private static string DisplayTitle(MediaStreamDto stream, string type)
    {
        var codec = stream.Codec.ToUpperInvariant();
        return type switch
        {
            "Video" => stream.Height is { } height ? $"{height.ToString(CultureInfo.InvariantCulture)}p {codec}" : codec,
            "Audio" => string.Join(' ', new[] { stream.Language?.ToUpperInvariant(), codec, ChannelLayout(stream.Channels) }.Where(part => !string.IsNullOrEmpty(part))),
            _ => string.Join(' ', new[] { stream.Language?.ToUpperInvariant(), codec }.Where(part => !string.IsNullOrEmpty(part))),
        };
    }

    private static string? ChannelLayout(int? channels) => channels switch
    {
        null => null,
        1 => "Mono",
        2 => "Stereo",
        6 => "5.1",
        8 => "7.1",
        var other => other.Value.ToString(CultureInfo.InvariantCulture) + "ch",
    };
}
