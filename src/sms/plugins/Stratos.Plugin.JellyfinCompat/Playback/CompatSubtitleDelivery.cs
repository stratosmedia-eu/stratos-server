// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: GetSubtitleProfile, GetExternalSubtitleProfile and SetDeviceSpecificSubtitleInfo, the delivery choice reduced to what the server can deliver (embedded, external file in vtt/srt/ass, burn-in), 2026-10-17.
// Derived from: jellyfin/MediaBrowser.Model/Dlna/StreamBuilder.cs @ 83d0d0e
// Derived from: jellyfin/Jellyfin.Api/Helpers/MediaInfoHelper.cs @ 83d0d0e

using System.Globalization;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Subtitles;
using Stratos.Plugin.JellyfinCompat.Model;

namespace Stratos.Plugin.JellyfinCompat.Playback;

/// <summary>
/// Decides, for every subtitle stream of a media source, how the app receives it, and writes Jellyfin's
/// <c>DeliveryMethod</c> and <c>DeliveryUrl</c> into the stream (JFC-04.3). The apps read these from the answer to
/// <c>PlaybackInfo</c>: jellyfin-web adds an <c>External</c> stream as a text track from its URL, the Android TV app hands it to
/// ExoPlayer, and an <c>Encode</c> stream makes them ask again with the stream's index so the server burns it in.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rules</b> (Jellyfin's, cut down to what Stratos delivers): <c>Embed</c> when the app lists the stream's own codec as an
/// embedded format and the video is not transcoded (the app reads it inside the file). Else <c>External</c> when the app
/// lists an external format and the stream is text: the file at <c>Subtitles/{index}/0/Stream.{format}</c>, in the app's
/// format when the server can convert to it (WebVTT, SubRip, ASS; <c>ssa</c> gets ASS). Else <c>Encode</c>: burned in when
/// chosen, which is what the decision does for a picture subtitle the app cannot draw.
/// </para>
/// <para>
/// <b>Smart-TV web apps</b> (Samsung Tizen, LG webOS): their profile may list an embedded format their player cannot show in
/// direct play (GAPS #93: the track is offered, never requested). For these clients a text stream is never answered
/// <c>Embed</c> when the profile lists an external format: it goes <c>External</c> (see <see cref="CannotRenderEmbedded"/>).
/// </para>
/// <para>
/// A stream the app takes <c>Embed</c> that is itself in a file next to the video is delivered <c>External</c> instead: only
/// a stream inside the video can be read from it.
/// </para>
/// </remarks>
internal static class CompatSubtitleDelivery
{
    /// <summary>Jellyfin's name of the delivery where the app reads the stream from the video.</summary>
    public const string Embed = "Embed";

    /// <summary>Jellyfin's name of the delivery as a separate file.</summary>
    public const string External = "External";

    /// <summary>Jellyfin's name of the delivery burned into the video.</summary>
    public const string Encode = "Encode";

    // The file extension the route accepts and the format name the app used; what is not here cannot be delivered.
    private static readonly string[] _external = ["vtt", "webvtt", "srt", "subrip", "ass", "ssa"];

    /// <summary>Tells whether the client is a smart-TV web app that cannot show embedded text subtitles in direct play.</summary>
    /// <param name="device">What the app sent about itself in the <c>MediaBrowser</c> header, or <c>null</c>.</param>
    /// <param name="userAgent">The browser's user agent of the request, or <c>null</c>. A TV app's requests carry <c>Tizen</c> or <c>Web0S</c> there even when the header has no names.</param>
    /// <returns><c>true</c> for Samsung Tizen and LG webOS devices, recognised by their device, client or user agent.</returns>
    public static bool CannotRenderEmbedded(CompatDevice? device, string? userAgent = null)
    {
        string[] markers = ["samsung", "tizen", "webos", "web0s", "lg smart"];
        return (userAgent is not null && markers.Any(marker => userAgent.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            || (device is not null
                && new[] { device.Name, device.Client }.Any(name => name is not null && markers.Any(marker => name.Contains(marker, StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>Gets the formats the app takes as a separate file, lower case, that the server can deliver.</summary>
    /// <param name="profile">The app's device profile.</param>
    /// <returns>The formats of its subtitle profiles with the method <c>External</c>.</returns>
    public static IEnumerable<string> ExternalFormats(JellyfinDeviceProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return (profile.SubtitleProfiles ?? [])
            .Where(each => string.Equals(each.Method, External, StringComparison.OrdinalIgnoreCase) && each.Format is not null)
            .Select(each => each.Format!.Trim().ToLowerInvariant())
            .Where(format => _external.Contains(format))
            .Distinct(StringComparer.Ordinal);
    }

    /// <summary>Sets the delivery of every subtitle stream of a media source.</summary>
    /// <param name="source">The media source.</param>
    /// <param name="profile">The app's device profile, or <c>null</c> when it sent none (nothing is set then).</param>
    /// <param name="transcoded">Whether the video is transcoded for this playback.</param>
    /// <param name="token">The app's token, to put in the URLs the way Jellyfin does (<c>ApiKey</c>), or <c>null</c>.</param>
    /// <param name="device">What the app sent about itself, or <c>null</c>.</param>
    /// <param name="userAgent">The browser's user agent of the request, or <c>null</c>.</param>
    /// <returns>The media source with its streams updated.</returns>
    public static MediaSourceInfo Apply(MediaSourceInfo source, JellyfinDeviceProfile? profile, bool transcoded, string? token, CompatDevice? device = null, string? userAgent = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (profile is null || source.MediaStreams.All(stream => stream.Type != "Subtitle"))
        {
            return source;
        }

        var external = ExternalFormats(profile).ToArray();
        var embedded = external.Length > 0 && CannotRenderEmbedded(device, userAgent)
            ? []
            : (profile.SubtitleProfiles ?? [])
                .Where(each => string.Equals(each.Method, Embed, StringComparison.OrdinalIgnoreCase) && each.Format is not null)
                .Select(each => each.Format!.Trim().ToLowerInvariant())
                .ToArray();
        return source with
        {
            MediaStreams = [.. source.MediaStreams.Select(stream => stream.Type == "Subtitle" ? Choose(source.Id, stream, embedded, external, transcoded, token) : stream)],
        };
    }

    private static MediaStream Choose(string sourceId, MediaStream stream, string[] embedded, string[] external, bool transcoded, string? token)
    {
        if (!stream.IsExternal && !transcoded && embedded.Any(format => SameCodec(format, stream.Codec)))
        {
            return stream with { DeliveryMethod = Embed };
        }

        var isText = !SubtitleCodecs.IsImage(stream.Codec);
        if (isText && external.Length > 0)
        {
            // The app's own format first (no conversion), else its first one.
            var format = external.FirstOrDefault(each => SameCodec(each, stream.Codec)) ?? external[0];
            var url = string.Create(CultureInfo.InvariantCulture, $"/Videos/{sourceId}/{sourceId}/Subtitles/{stream.Index}/0/Stream.{format}");
            if (token is not null)
            {
                url += "?ApiKey=" + Uri.EscapeDataString(token);
            }

            return stream with { DeliveryMethod = External, DeliveryUrl = url, IsExternalUrl = false };
        }

        return stream with { DeliveryMethod = Encode };
    }

    // "srt" and "subrip", "vtt" and "webvtt", "ass" and "ssa" name the same codec in Jellyfin's profiles and in FFmpeg.
    private static bool SameCodec(string format, string codec) => Canonical(format) == Canonical(codec);

    private static string Canonical(string name) => name.ToLowerInvariant() switch
    {
        "srt" or "subrip" => "subrip",
        "vtt" or "webvtt" => "webvtt",
        "ass" or "ssa" => "ass",
        "pgssub" or "pgs" => "hdmv_pgs_subtitle",
        "dvdsub" => "dvd_subtitle",
        "dvbsub" => "dvb_subtitle",
        var other => other,
    };
}
