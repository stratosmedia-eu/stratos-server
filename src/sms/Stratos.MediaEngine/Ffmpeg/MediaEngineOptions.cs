// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>Which program serves the FFmpeg calls: the <c>Stratos:MediaEngine</c> configuration section (ENG-SME-01, D-31).</summary>
/// <remarks>
/// With <see cref="EngineSme"/> every call goes to the Stratos Media Engine (<c>sme</c>), which serves what it can and hands
/// the rest to FFmpeg itself. Where <c>sme</c> is not found, or does not start, the server calls FFmpeg directly and warns once.
/// <see cref="EngineFfmpeg"/> is the emergency switch: one setting and a restart. Experimental.
/// </remarks>
public sealed class MediaEngineOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Stratos:MediaEngine";

    /// <summary>The value of <see cref="Engine"/> for calling FFmpeg directly (the default).</summary>
    public const string EngineFfmpeg = "ffmpeg";

    /// <summary>The value of <see cref="Engine"/> for calling <c>sme</c> first.</summary>
    public const string EngineSme = "sme";

    /// <summary>The name of the environment variable that holds an explicit <c>sme</c> location.</summary>
    public const string SmeEnvironmentVariable = "STRATOS_SME_PATH";

    /// <summary>Gets or sets the engine: <c>ffmpeg</c> (default) or <c>sme</c>. Any other value counts as <c>ffmpeg</c> and is warned about.</summary>
    public string Engine { get; set; } = EngineFfmpeg;

    /// <summary>
    /// Gets or sets the <c>sme</c> executable, or the directory that holds it. Empty means: the <c>STRATOS_SME_PATH</c> environment
    /// variable, then <c>sme</c> below the application directory, then the <c>PATH</c>. A path set here or in the variable is
    /// explicit: when it is unusable, FFmpeg is called directly and no other copy is tried.
    /// </summary>
    public string? SmePath { get; set; }
}
