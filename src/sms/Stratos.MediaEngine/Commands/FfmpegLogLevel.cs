// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>How much FFmpeg writes to its error output (<c>-v</c>). The runner keeps the end of it for the log.</summary>
public enum FfmpegLogLevel
{
    /// <summary>Errors only: the default.</summary>
    Error,

    /// <summary>Errors and warnings.</summary>
    Warning,

    /// <summary>FFmpeg's usual output, for diagnosis.</summary>
    Info,
}
