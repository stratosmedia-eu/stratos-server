// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>One quality step the server offers for an item (<c>GET /api/v1/items/{id}/quality-options</c>).</summary>
/// <param name="Name">A stable name: <c>auto</c>, <c>original</c> or a tier name from <see cref="PlaybackQualities"/> (<c>1080p</c>).</param>
/// <param name="Kind">What the step asks of the server.</param>
/// <param name="Height">The picture height in pixels the step stands for; omitted for <c>auto</c> and when the file's size is unknown.</param>
/// <param name="MaxBitrate">
/// The value for <c>PlaybackInfoRequest.MaxBitrate</c> that selects the step, in bits per second; omitted for <c>auto</c>.
/// </param>
public sealed record QualityOptionDto(string Name, QualityOptionKind Kind, int? Height = null, long? MaxBitrate = null);
