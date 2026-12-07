// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Intro;

/// <summary>Settings for the audio fingerprints that intro and credits detection starts from (INTRO-01), section <c>Stratos:Intro</c>.</summary>
public sealed class IntroOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Stratos:Intro";

    /// <summary>Gets or sets how many minutes from the start of an episode are fingerprinted (where the intro is).</summary>
    public int FirstMinutes { get; set; } = 10;

    /// <summary>Gets or sets how many minutes from the end of an episode are fingerprinted (where the credits are).</summary>
    public int LastMinutes { get; set; } = 5;

    /// <summary>Gets or sets the path of <c>fpcalc</c> (Chromaprint), or empty to look for it on the <c>PATH</c>.</summary>
    public string FpcalcPath { get; set; } = string.Empty;

    /// <summary>Gets or sets how many seconds one <c>fpcalc</c> run may take.</summary>
    public int FpcalcTimeoutSeconds { get; set; } = 120;

    /// <summary>Gets or sets whether WAV files from failed fingerprints are kept in the cache for up to seven days.</summary>
    public bool KeepFailedAudio { get; set; }
}
