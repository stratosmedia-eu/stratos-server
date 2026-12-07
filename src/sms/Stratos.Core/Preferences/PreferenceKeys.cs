// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Preferences;

/// <summary>
/// Every preference key of the defaults chain, in one place (SETTINGS-01, owner requests R10, R13, R24, R32). A value is
/// stored as text: a JSON array where the key holds a list in order, plain text otherwise.
/// </summary>
public static class PreferenceKeys
{
    /// <summary>Audio languages to pick, up to three in order of preference (BCP 47 tags, JSON array).</summary>
    public const string AudioLanguages = "audio.languages";

    /// <summary>Subtitle languages to pick, up to three in order of preference (BCP 47 tags, JSON array).</summary>
    public const string SubtitleLanguages = "subtitles.languages";

    /// <summary>Metadata languages to show, in order of preference, English as the last fallback (BCP 47 tags, JSON array).</summary>
    public const string MetadataLanguages = "metadata.languages";

    /// <summary>Whether to transcode even when the device could play the file directly (<c>true</c> or <c>false</c>).</summary>
    public const string ForceTranscode = "playback.forceTranscode";

    /// <summary>Which edge the shell bar sits on: <c>top</c> (default) or <c>bottom</c> (S7020).</summary>
    public const string ShellBar = "shell.bar";

    /// <summary>Which side the shell rail sits on: <c>left</c> (default) or <c>right</c> (S7020).</summary>
    public const string ShellRail = "shell.rail";

    /// <summary>The entries of the shell's top bar, in order (JSON array of entry ids, CLI-UI-10).</summary>
    public const string ShellTopItems = "shell.topItems";

    /// <summary>The entries of the shell's side rail, in order (JSON array of entry ids, CLI-UI-10).</summary>
    public const string ShellRailItems = "shell.railItems";

    /// <summary>Subtitle text size: <c>small</c>, <c>medium</c> (default) or <c>large</c> (SUB-05.3).</summary>
    public const string SubtitleSize = "subtitles.size";

    /// <summary>Subtitle style preset: <c>shadow</c> (default), <c>box</c>, <c>contrast</c> or <c>inverse</c> (SUB-05.3).</summary>
    public const string SubtitleStyle = "subtitles.style";

    /// <summary>Gets every key above.</summary>
    public static IReadOnlyList<string> All { get; } = [AudioLanguages, SubtitleLanguages, MetadataLanguages, ForceTranscode, ShellBar, ShellRail, ShellTopItems, ShellRailItems, SubtitleSize, SubtitleStyle];
}
