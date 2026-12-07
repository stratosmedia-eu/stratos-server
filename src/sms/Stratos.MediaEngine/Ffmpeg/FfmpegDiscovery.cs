// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>The result of looking for FFmpeg: either a toolchain or a note that says what is wrong.</summary>
/// <param name="Status">The outcome class.</param>
/// <param name="Message">A one-line note for the log and the health entry. It never contains command output.</param>
/// <param name="Toolchain">The toolchain when <paramref name="Status"/> is <see cref="FfmpegStatus.Available"/>, else <c>null</c>.</param>
public sealed record FfmpegDiscovery(FfmpegStatus Status, string Message, FfmpegToolchain? Toolchain);
