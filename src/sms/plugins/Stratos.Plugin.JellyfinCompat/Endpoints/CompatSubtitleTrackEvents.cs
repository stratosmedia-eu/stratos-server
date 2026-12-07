// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Stratos.Core.Subtitles;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// Turns a WebVTT track into Jellyfin's JSON subtitle form (<c>Stream.js</c>): <c>{"TrackEvents":[{"Id","Text","StartPositionTicks","EndPositionTicks"}]}</c>.
/// </summary>
/// <remarks>
/// The cues come from <see cref="WebVttCueParser"/>; ticks are Jellyfin's 100 ns units (this is the compat API). The id is the cue's
/// number from 1, line breaks stay <c>\n</c> and inline tags stay in the text, as in Jellyfin.
/// </remarks>
internal static partial class CompatSubtitleTrackEvents
{
    private const long TicksPerMillisecond = 10_000;

    // Letters of every script stay readable (subtitles are mostly not ASCII); HTML-sensitive characters stay escaped.
    private static readonly CompatSubtitleJsonContext Json = new(new JsonSerializerOptions
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    });

    /// <summary>Converts a WebVTT document.</summary>
    /// <param name="webVtt">The WebVTT text.</param>
    /// <param name="startPositionTicks">Cues that end before this position are left out; times are not shifted (the HLS timeline of Stratos is the video's).</param>
    /// <returns>The JSON document as UTF-8 bytes.</returns>
    public static byte[] Convert(string webVtt, long startPositionTicks = 0)
    {
        var events = new List<TrackEvent>();
        foreach (var cue in WebVttCueParser.Parse(webVtt))
        {
            var end = cue.EndMs * TicksPerMillisecond;
            if (end >= startPositionTicks)
            {
                events.Add(new TrackEvent((events.Count + 1).ToString(CultureInfo.InvariantCulture), cue.Text, cue.StartMs * TicksPerMillisecond, end));
            }
        }

        return JsonSerializer.SerializeToUtf8Bytes(new TrackEventsDocument(events), Json.TrackEventsDocument);
    }

    internal sealed record TrackEventsDocument([property: JsonPropertyName("TrackEvents")] IReadOnlyList<TrackEvent> Events);

    internal sealed record TrackEvent(string Id, string Text, long StartPositionTicks, long EndPositionTicks);

    [JsonSerializable(typeof(TrackEventsDocument))]
    internal sealed partial class CompatSubtitleJsonContext : JsonSerializerContext;
}
