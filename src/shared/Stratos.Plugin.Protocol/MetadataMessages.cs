// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Protocol;

/// <summary>
/// Translates between the metadata contracts of <c>Stratos.Plugin.Abstractions</c> and the messages of
/// <c>metadata.proto</c>, in both directions, so a .NET host and a .NET worker describe an item the same way.
/// </summary>
/// <remarks>
/// A message comes from another process, so reading one checks it: a message that cannot be a valid contract value (an
/// unknown enum, an impossible date, a found answer without metadata) throws <see cref="FormatException"/>. The host
/// counts that as a failed call of the worker.
/// </remarks>
public static class MetadataMessages
{
    /// <summary>The deepest chain of parents a message may carry (episode → season → series is three).</summary>
    public const int MaxParentDepth = 8;

    /// <summary>The longest title, sort title, genre, certification, or language a message may carry, in characters.</summary>
    public const int MaxTextLength = 500;

    /// <summary>The longest overview, in characters.</summary>
    public const int MaxOverviewLength = 20_000;

    /// <summary>The longest image location, in characters.</summary>
    public const int MaxLocationLength = 2_000;

    /// <summary>The most genres, content ratings, or external IDs one message may carry.</summary>
    public const int MaxListCount = 50;

    /// <summary>The most images one message may carry.</summary>
    public const int MaxImages = 200;

    /// <summary>The longest external ID value, in characters.</summary>
    public const int MaxExternalIdLength = 200;

    /// <summary>Writes a request.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    public static V1.MetadataRequest ToMessage(MetadataRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var message = new V1.MetadataRequest { Item = ToMessage(request.Item), Language = request.Language };
        if (request.RootId is { } rootId)
        {
            message.RootId = rootId.ToString("D");
        }

        if (request.Path is { } path)
        {
            message.Path = path;
        }

        return message;
    }

    /// <summary>Reads a request.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The request.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="message"/> is <c>null</c>.</exception>
    /// <exception cref="FormatException">Thrown when the message is not a valid request.</exception>
    public static MetadataRequest FromMessage(V1.MetadataRequest message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var item = message.Item ?? throw new FormatException("A metadata request names no item.");
        Guid? rootId = null;
        if (message.HasRootId)
        {
            rootId = Guid.TryParse(message.RootId, out var parsed) ? parsed : throw new FormatException("The root identifier is not a UUID.");
        }

        return new MetadataRequest(FromMessage(item, depth: 0))
        {
            Language = message.Language.Length == 0 ? MetadataRequest.DefaultLanguage : message.Language,
            RootId = rootId,
            Path = message.HasPath ? message.Path : null,
        };
    }

    /// <summary>Writes metadata.</summary>
    /// <param name="metadata">The metadata.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="metadata"/> is <c>null</c>.</exception>
    public static V1.ItemMetadata ToMessage(ItemMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        var message = new V1.ItemMetadata();
        if (metadata.Title is { } title) { message.Title = title; }
        if (metadata.OriginalTitle is { } originalTitle) { message.OriginalTitle = originalTitle; }
        if (metadata.SortTitle is { } sortTitle) { message.SortTitle = sortTitle; }
        if (metadata.Overview is { } overview) { message.Overview = overview; }
        if (metadata.Year is { } year) { message.Year = year; }
        if (metadata.RuntimeMs is { } runtimeMs) { message.RuntimeMs = runtimeMs; }
        if (metadata.CommunityRating is { } rating) { message.CommunityRating = rating; }
        if (metadata.PremiereDate is { } date)
        {
            message.PremiereDate = new V1.Date { Year = date.Year, Month = date.Month, Day = date.Day };
        }

        message.Genres.AddRange(metadata.Genres);
        message.ContentRatings.AddRange(metadata.ContentRatings.Select(each =>
        {
            var rating = new V1.ContentRating { Country = each.Country, Certification = each.Certification };
            if (each.MinimumAge is { } age)
            {
                rating.MinimumAge = age;
            }

            return rating;
        }));
        message.Images.AddRange(metadata.Images.Select(ToMessage));
        AddAll(message.ExternalIds, metadata.ExternalIds.Values);
        return message;
    }

    /// <summary>Reads metadata.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The metadata.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="message"/> is <c>null</c>.</exception>
    /// <exception cref="FormatException">Thrown when the message is not valid metadata.</exception>
    public static ItemMetadata FromMessage(V1.ItemMetadata message)
    {
        ArgumentNullException.ThrowIfNull(message);
        DateOnly? premiere = null;
        if (message.PremiereDate is { } date)
        {
            premiere = date.Year is >= 1 and <= 9999 && date.Month is >= 1 and <= 12 && date.Day >= 1 && date.Day <= DateTime.DaysInMonth(date.Year, date.Month)
                ? new DateOnly(date.Year, date.Month, date.Day)
                : throw new FormatException("The premiere date is not a calendar date.");
        }

        if (message.Genres.Count > MaxListCount || message.ContentRatings.Count > MaxListCount || message.Images.Count > MaxImages)
        {
            throw new FormatException("The metadata lists too many genres, ratings, or images.");
        }

        if (message.HasCommunityRating && (!double.IsFinite(message.CommunityRating) || message.CommunityRating is < 0 or > 10))
        {
            throw new FormatException("A community rating is between 0 and 10.");
        }

        return new ItemMetadata
        {
            Title = message.HasTitle ? Text(message.Title, MaxTextLength) : null,
            OriginalTitle = message.HasOriginalTitle ? Text(message.OriginalTitle, MaxTextLength) : null,
            SortTitle = message.HasSortTitle ? Text(message.SortTitle, MaxTextLength) : null,
            Overview = message.HasOverview ? Text(message.Overview, MaxOverviewLength, allowLineBreaks: true) : null,
            Year = message.HasYear ? Range(message.Year, 1, 9999) : null,
            PremiereDate = premiere,
            RuntimeMs = message.HasRuntimeMs ? Range(message.RuntimeMs, 0, long.MaxValue) : null,
            CommunityRating = message.HasCommunityRating ? message.CommunityRating : null,
            Genres = [.. message.Genres.Select(genre => Text(genre, MaxTextLength))],
            ContentRatings = [.. message.ContentRatings.Select(rating => new MetadataContentRating(
                Text(rating.Country, MaxTextLength), Text(rating.Certification, MaxTextLength), rating.HasMinimumAge ? Range(rating.MinimumAge, 0, 100) : null))],
            Images = [.. message.Images.Select(FromMessage)],
            ExternalIds = ExternalIds(message.ExternalIds),
        };
    }

    /// <summary>Writes the answer of a provider.</summary>
    /// <param name="result">The answer.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="result"/> is <c>null</c>.</exception>
    public static V1.GetMetadataResponse ToMessage(MetadataResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Status switch
        {
            MetadataStatus.Found => new V1.GetMetadataResponse { Status = V1.MetadataStatus.Found, Metadata = ToMessage(result.Metadata ?? ItemMetadata.Empty) },
            MetadataStatus.NotFound => new V1.GetMetadataResponse { Status = V1.MetadataStatus.NotFound },
            _ => new V1.GetMetadataResponse { Status = V1.MetadataStatus.Unavailable, Reason = result.Reason ?? string.Empty },
        };
    }

    /// <summary>Reads the answer of a provider.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="message"/> is <c>null</c>.</exception>
    /// <exception cref="FormatException">Thrown when the message is not a valid answer.</exception>
    public static MetadataResult FromMessage(V1.GetMetadataResponse message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.Status switch
        {
            V1.MetadataStatus.Found when message.Metadata is { } metadata => MetadataResult.Found(FromMessage(metadata)),
            V1.MetadataStatus.NotFound => MetadataResult.NotFound(),
            V1.MetadataStatus.Unavailable when !string.IsNullOrWhiteSpace(message.Reason) => MetadataResult.Unavailable(message.Reason),
            _ => throw new FormatException("A metadata answer is found with metadata, not found, or unavailable with a reason."),
        };
    }

    /// <summary>Writes a media type.</summary>
    /// <param name="mediaType">The media type.</param>
    /// <returns>The message value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="mediaType"/> is not defined.</exception>
    public static V1.MediaType ToMessage(MediaType mediaType) => mediaType switch
    {
        MediaType.Video => V1.MediaType.Video,
        MediaType.Music => V1.MediaType.Music,
        MediaType.Audiobook => V1.MediaType.Audiobook,
        MediaType.Podcast => V1.MediaType.Podcast,
        MediaType.Ebook => V1.MediaType.Ebook,
        MediaType.Comic => V1.MediaType.Comic,
        MediaType.Photo => V1.MediaType.Photo,
        _ => throw new ArgumentOutOfRangeException(nameof(mediaType), mediaType, "The media type has no protocol value."),
    };

    /// <summary>Reads a media type.</summary>
    /// <param name="mediaType">The message value.</param>
    /// <returns>The media type.</returns>
    /// <exception cref="FormatException">Thrown when the value is unspecified or unknown.</exception>
    public static MediaType FromMessage(V1.MediaType mediaType) => mediaType switch
    {
        V1.MediaType.Video => MediaType.Video,
        V1.MediaType.Music => MediaType.Music,
        V1.MediaType.Audiobook => MediaType.Audiobook,
        V1.MediaType.Podcast => MediaType.Podcast,
        V1.MediaType.Ebook => MediaType.Ebook,
        V1.MediaType.Comic => MediaType.Comic,
        V1.MediaType.Photo => MediaType.Photo,
        _ => throw new FormatException("The media type is unspecified or unknown."),
    };

    private static void AddAll(Google.Protobuf.Collections.MapField<string, string> target, IReadOnlyDictionary<string, string> values)
    {
        foreach (var (key, value) in values)
        {
            target[key] = value;
        }
    }

    private static V1.ItemIdentity ToMessage(ItemIdentity item)
    {
        var message = new V1.ItemIdentity { Kind = item.Kind.Value, Title = item.Title };
        if (item.Year is { } year) { message.Year = year; }
        if (item.IndexNumber is { } index) { message.IndexNumber = index; }
        if (item.IndexNumberEnd is { } end) { message.IndexNumberEnd = end; }
        AddAll(message.ExternalIds, item.ExternalIds.Values);
        if (item.Parent is { } parent)
        {
            message.Parent = ToMessage(parent);
        }

        return message;
    }

    private static ItemIdentity FromMessage(V1.ItemIdentity message, int depth)
    {
        if (depth > MaxParentDepth)
        {
            throw new FormatException($"An item has at most {MaxParentDepth} parents.");
        }

        if (!ItemKind.TryCreate(message.Kind, out var kind) || kind == ItemKind.Unknown || string.IsNullOrWhiteSpace(message.Title)
            || message.Title.Trim().Length > ItemIdentity.MaxTitleLength)
        {
            throw new FormatException("An item needs a known kind and a title.");
        }

        return new ItemIdentity(kind, Text(message.Title, ItemIdentity.MaxTitleLength))
        {
            Year = message.HasYear ? message.Year : null,
            IndexNumber = message.HasIndexNumber ? message.IndexNumber : null,
            IndexNumberEnd = message.HasIndexNumberEnd ? message.IndexNumberEnd : null,
            ExternalIds = ExternalIds(message.ExternalIds),
            Parent = message.Parent is { } parent ? FromMessage(parent, depth + 1) : null,
        };
    }

    private static V1.Image ToMessage(MetadataImage image)
    {
        var message = new V1.Image
        {
            Type = image.Type switch
            {
                ImageType.Primary => V1.ImageType.Primary,
                ImageType.Backdrop => V1.ImageType.Backdrop,
                ImageType.Logo => V1.ImageType.Logo,
                ImageType.Thumb => V1.ImageType.Thumb,
                _ => throw new ArgumentOutOfRangeException(nameof(image), image.Type, "The image type has no protocol value."),
            },
            Location = image.Location,
            IsRemote = image.IsRemote,
        };
        if (image.Language is { } language) { message.Language = language; }
        if (image.Width is { } width) { message.Width = width; }
        if (image.Height is { } height) { message.Height = height; }
        return message;
    }

    private static MetadataImage FromMessage(V1.Image message)
    {
        var type = message.Type switch
        {
            V1.ImageType.Primary => ImageType.Primary,
            V1.ImageType.Backdrop => ImageType.Backdrop,
            V1.ImageType.Logo => ImageType.Logo,
            V1.ImageType.Thumb => ImageType.Thumb,
            _ => throw new FormatException("The image type is unspecified or unknown."),
        };
        return !IsValidLocation(message.Location, message.IsRemote)
            ? throw new FormatException("An image is an http(s) URL, or a relative path inside the root that does not leave it.")
            : new MetadataImage(type, message.Location, message.IsRemote)
            {
                Language = message.HasLanguage ? Text(message.Language, MaxTextLength) : null,
                Width = message.HasWidth ? Range(message.Width, 1, 100_000) : null,
                Height = message.HasHeight ? Range(message.Height, 1, 100_000) : null,
            };
    }

    /// <summary>Reads what a worker says about one of its providers, as <c>ListProviders</c> answers it.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The provider's description.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="message"/> is <c>null</c>.</exception>
    /// <exception cref="FormatException">Thrown when the message breaks a rule of <see cref="ProviderDescription"/>.</exception>
    public static ProviderDescription FromMessage(V1.ProviderInfo message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!Abstractions.PluginDescriptor.IsValidId(message.Name) || message.SupportedKinds.Count is 0 or > MaxListCount)
        {
            throw new FormatException("A provider has a lowercase key for a name and supports 1 to 50 item kinds.");
        }

        var kinds = message.SupportedKinds
            .Select(key => ItemKind.TryCreate(key, out var kind) && kind != ItemKind.Unknown ? kind : throw new FormatException("A supported kind is not an item kind."))
            .Distinct()
            .ToArray();
        var priority = message.HasPriority ? message.Priority : Abstractions.Extensions.IExtension.DefaultPriority;
        return priority is < ProviderDescription.MinPriority or > ProviderDescription.MaxPriority
            ? throw new FormatException($"A provider's priority is between {ProviderDescription.MinPriority} and {ProviderDescription.MaxPriority}.")
            : new ProviderDescription(message.Name, FromMessage(message.MediaType), kinds, priority);
    }

    private static string Text(string value, int maxLength, bool allowLineBreaks = false) =>
        value.Length <= maxLength && !value.Any(c => char.IsControl(c) && !(allowLineBreaks && c is '\n' or '\r' or '\t'))
            ? value
            : throw new FormatException($"A text is at most {maxLength} characters, without control characters.");

    private static T Range<T>(T value, T min, T max)
        where T : struct, IComparable<T> =>
        value.CompareTo(min) >= 0 && value.CompareTo(max) <= 0 ? value : throw new FormatException($"A number is between {min} and {max}.");

    private static ExternalIdsDto ExternalIds(Google.Protobuf.Collections.MapField<string, string> values) =>
        values.Count <= MaxListCount && values.All(pair => Abstractions.PluginDescriptor.IsValidId(pair.Key) && pair.Value.Length is > 0 and <= MaxExternalIdLength && !pair.Value.Any(char.IsControl))
            ? new ExternalIdsDto(values)
            : throw new FormatException("External IDs have lowercase provider keys and values of 1 to 200 characters, at most 50 of them.");

    // A remote image is an absolute http(s) URL without user info; a local one a relative path that cannot leave the
    // root (storage still checks it against the root when it reads it).
    private static bool IsValidLocation(string location, bool isRemote)
    {
        if (location.Length is 0 or > MaxLocationLength || location.Any(char.IsControl))
        {
            return false;
        }

        if (isRemote)
        {
            return Uri.TryCreate(location, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
                && uri.UserInfo.Length == 0 && uri.Host.Length > 0;
        }

        return !location.StartsWith('/') && !location.Contains('\\', StringComparison.Ordinal) && !location.Contains(':', StringComparison.Ordinal)
            && location.Split('/').All(part => part.Length > 0 && part != "." && part != "..");
    }
}
