// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.MediaServer.Audio;

/// <summary>The errors of audio analysis.</summary>
internal static class AudioErrors
{
    /// <summary>Gets the error for an analysis that FFmpeg ran but that gave no usable result (no audio stream, an empty file).</summary>
    public static Error AnalysisFailed { get; } = Error.Unprocessable(
        "audio.analysisFailed",
        "The audio of this file could not be measured.");

    /// <summary>Gets the error for an item that, or whose root, does not exist.</summary>
    /// <param name="itemId">The item.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error ItemNotFound(Guid itemId) => Error.NotFound(
        "audio.itemNotFound",
        $"No file to analyse for item '{itemId}'.");
}
