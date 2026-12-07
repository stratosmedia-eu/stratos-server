// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Stratos.Plugin.JellyfinCompat.Endpoints;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>Tests of the JSON subtitle form of the compat port (CAPI-22).</summary>
public sealed class CompatSubtitleTrackEventsTests
{
    /// <summary>Verifies ticks, ids, the kept line break and tag, and that cue settings are gone.</summary>
    [Fact]
    public void Convert_MultiLineCueWithSettings_GivesTrackEventsInTicks()
    {
        // Act
        var json = Encoding.UTF8.GetString(CompatSubtitleTrackEvents.Convert("WEBVTT\n\n00:00:01.000 --> 01:00:02.500 align:start\nA\nB\n\n00:00:05.000 --> 00:00:06.000\nC\n"));

        // Assert
        json.Should().Be("{\"TrackEvents\":[{\"Id\":\"1\",\"Text\":\"A\\nB\",\"StartPositionTicks\":10000000,\"EndPositionTicks\":36025000000},"
            + "{\"Id\":\"2\",\"Text\":\"C\",\"StartPositionTicks\":50000000,\"EndPositionTicks\":60000000}]}");
    }

    /// <summary>Verifies an empty track gives an empty list.</summary>
    [Fact]
    public void Convert_EmptyTrack_GivesEmptyList()
    {
        Encoding.UTF8.GetString(CompatSubtitleTrackEvents.Convert("WEBVTT\n")).Should().Be("{\"TrackEvents\":[]}");
    }

    /// <summary>Verifies that a start position drops cues that ended before it and does not shift the others.</summary>
    [Fact]
    public void Convert_StartPosition_DropsEarlierCuesWithoutShifting()
    {
        // Act
        var json = Encoding.UTF8.GetString(CompatSubtitleTrackEvents.Convert("WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nA\n\n00:00:10.000 --> 00:00:11.000\nB\n", 50_000_000));

        // Assert
        json.Should().Be("{\"TrackEvents\":[{\"Id\":\"1\",\"Text\":\"B\",\"StartPositionTicks\":100000000,\"EndPositionTicks\":110000000}]}");
    }
}
