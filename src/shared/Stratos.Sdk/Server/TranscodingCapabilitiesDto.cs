// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>The FFmpeg version and the hardware/software codecs the server can use for transcoding.</summary>
/// <param name="FfmpegPath">The configured FFmpeg executable, or <see langword="null"/> when FFmpeg is unavailable.</param>
/// <param name="FfmpegVersion">The FFmpeg version, or <see langword="null"/> when unavailable.</param>
/// <param name="ProbedAt">When this capability matrix was last refreshed.</param>
/// <param name="Backends">The software backend and hardware backends that passed their probes.</param>
public sealed record TranscodingCapabilitiesDto(
    IReadOnlyList<TranscodingBackendDto> Backends,
    string? FfmpegPath = null,
    string? FfmpegVersion = null,
    DateTimeOffset? ProbedAt = null);

/// <summary>A transcoding backend and the codecs it successfully decoded or encoded.</summary>
/// <param name="Name">The backend name, such as <c>software</c>, <c>vaapi</c>, or <c>nvenc</c>.</param>
/// <param name="Device">The selected device, when FFmpeg identifies one.</param>
/// <param name="Decode">Logical codec names decoded by this backend.</param>
/// <param name="Encode">Logical codec names encoded by this backend.</param>
public sealed record TranscodingBackendDto(
    string Name,
    IReadOnlyList<string> Decode,
    IReadOnlyList<string> Encode,
    string? Device = null);
