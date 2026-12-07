// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.SignIns;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Plugin.JellyfinCompat.Playback;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>Tests for how the subtitle delivery is chosen (JFC-04.3, GAPS #93).</summary>
public sealed class CompatSubtitleDeliveryTests
{
    private static readonly JellyfinDeviceProfile _profile = new()
    {
        SubtitleProfiles =
        [
            new JellyfinSubtitleProfile("srt", "Embed"),
            new JellyfinSubtitleProfile("vtt", "External"),
        ],
    };

    private static MediaSourceInfo Source() => new("s1", "Movie", [new MediaStream(2, "Subtitle", "subrip")]);

    /// <summary>
    /// Verifies that a generic client that lists embedded SubRip gets <c>Embed</c> in direct play, as before.
    /// </summary>
    [Fact]
    public void Apply_EmbedListedByOrdinaryClient_AnswersEmbed()
    {
        var result = CompatSubtitleDelivery.Apply(Source(), _profile, false, null, new CompatDevice("d", "Pixel", "Jellyfin Android", "1"));

        result.MediaStreams[0].DeliveryMethod.Should().Be("Embed");
    }

    /// <summary>
    /// Verifies that a Samsung TV app that lists embedded SubRip gets the text track as an external file instead.
    /// </summary>
    [Fact]
    public void Apply_EmbedListedBySamsungTv_AnswersExternal()
    {
        var result = CompatSubtitleDelivery.Apply(Source(), _profile, false, "tok", new CompatDevice("d", "Samsung Smart TV", "Jellyfin Web", "1"));

        result.MediaStreams[0].DeliveryMethod.Should().Be("External");
        result.MediaStreams[0].DeliveryUrl.Should().Be("/Videos/s1/s1/Subtitles/2/0/Stream.vtt?ApiKey=tok");
    }

    /// <summary>
    /// Verifies that a TV app that lists no external format keeps the embedded answer (nothing else can be delivered).
    /// </summary>
    [Fact]
    public void Apply_SamsungTvWithoutExternalFormat_KeepsEmbed()
    {
        var profile = new JellyfinDeviceProfile { SubtitleProfiles = [new JellyfinSubtitleProfile("srt", "Embed")] };

        var result = CompatSubtitleDelivery.Apply(Source(), profile, false, null, new CompatDevice("d", "Samsung Smart TV", null, null));

        result.MediaStreams[0].DeliveryMethod.Should().Be("Embed");
    }

    /// <summary>
    /// Verifies that a Tizen TV whose request names no device or client (only the browser's user agent says Tizen) gets the text track as an external file.
    /// </summary>
    [Fact]
    public void Apply_EmbedFromTizenUserAgentWithoutNames_AnswersExternal()
    {
        var result = CompatSubtitleDelivery.Apply(Source(), _profile, false, "tok", null, "Mozilla/5.0 (SMART-TV; LINUX; Tizen 9.0) AppleWebKit/537.36");

        result.MediaStreams[0].DeliveryMethod.Should().Be("External");
    }

    /// <summary>
    /// Verifies that an LG webOS TV recognised by its user agent (<c>Web0S</c>) gets the text track as an external file.
    /// </summary>
    [Fact]
    public void Apply_EmbedFromWebOsUserAgent_AnswersExternal()
    {
        var result = CompatSubtitleDelivery.Apply(Source(), _profile, false, "tok", null, "Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36");

        result.MediaStreams[0].DeliveryMethod.Should().Be("External");
    }

    /// <summary>
    /// Verifies that a desktop browser with no device names keeps the embedded answer.
    /// </summary>
    [Fact]
    public void Apply_EmbedFromDesktopBrowser_KeepsEmbed()
    {
        var result = CompatSubtitleDelivery.Apply(Source(), _profile, false, null, null, "Mozilla/5.0 (X11; Linux x86_64) Firefox/140.0");

        result.MediaStreams[0].DeliveryMethod.Should().Be("Embed");
    }

    // The subtitle profiles jellyfin-web builds for a Tizen TV (the Jellyfin Tizen app wraps jellyfin-web; browser.tizen makes
    // supportsTextTracks() true, SSA rendering is on by default, PGS rendering off): vtt, ass and ssa, all External, and no Embed entry.
    // Source: jellyfin-web src/scripts/browserDeviceProfile.js ("Subtitle profiles", @ fb9fff4), jellyfin-tizen @ 31408c1.
    private static readonly JellyfinDeviceProfile _tizenWebProfile = new()
    {
        SubtitleProfiles =
        [
            new JellyfinSubtitleProfile("vtt", "External"),
            new JellyfinSubtitleProfile("ass", "External"),
            new JellyfinSubtitleProfile("ssa", "External"),
        ],
    };

    /// <summary>
    /// Verifies that with the real Tizen app profile (external vtt, ass, ssa; no embedded entry) an embedded SubRip track in a
    /// direct-play file is offered as an external WebVTT stream, as Jellyfin's StreamBuilder answers (conversion to the first external profile).
    /// </summary>
    [Fact]
    public void Apply_TizenAppProfileEmbeddedSubRipDirectPlay_OffersExternalWebVtt()
    {
        var result = CompatSubtitleDelivery.Apply(Source(), _tizenWebProfile, false, "tok", null, "Mozilla/5.0 (SMART-TV; LINUX; Tizen 9.0) AppleWebKit/537.36");

        result.MediaStreams[0].DeliveryMethod.Should().Be("External");
        result.MediaStreams[0].DeliveryUrl.Should().Be("/Videos/s1/s1/Subtitles/2/0/Stream.vtt?ApiKey=tok");
    }

    /// <summary>
    /// Verifies that the Tizen profile plus an embedded SubRip entry (a variant of the app that claims it) still gets external WebVTT.
    /// </summary>
    [Fact]
    public void Apply_TizenAppProfileClaimingEmbeddedSrt_StillOffersExternalWebVtt()
    {
        var profile = new JellyfinDeviceProfile { SubtitleProfiles = [new JellyfinSubtitleProfile("srt", "Embed"), .. _tizenWebProfile.SubtitleProfiles!] };

        var result = CompatSubtitleDelivery.Apply(Source(), profile, false, null, null, "Mozilla/5.0 (SMART-TV; LINUX; Tizen 9.0) AppleWebKit/537.36");

        result.MediaStreams[0].DeliveryMethod.Should().Be("External");
        result.MediaStreams[0].DeliveryUrl.Should().Be("/Videos/s1/s1/Subtitles/2/0/Stream.vtt");
    }

    /// <summary>
    /// Verifies that the profile of a device is logged once, again only when it changes, and that a missing device id always logs.
    /// </summary>
    [Fact]
    public void ShouldLog_SameDeviceTwice_LogsOnceUntilProfilesChange()
    {
        var id = Guid.NewGuid().ToString("N");

        CompatSubtitleProfileLogGate.ShouldLog(id, "vtt:External").Should().BeTrue();
        CompatSubtitleProfileLogGate.ShouldLog(id, "vtt:External").Should().BeFalse();
        CompatSubtitleProfileLogGate.ShouldLog(id, "vtt:External,ass:External").Should().BeTrue();
        CompatSubtitleProfileLogGate.ShouldLog(null, "vtt:External").Should().BeTrue();
    }
}
