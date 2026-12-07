// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>The answer of <c>GET /api/v1/items/{id}/quality-options</c>: the steps a viewer may choose for this item.</summary>
/// <param name="Options">
/// Always starts with <c>auto</c>; then <c>original</c> when the file's bitrate is known; then the transcode steps from the
/// highest to the lowest. Steps the file cannot reach (a larger picture, a higher bitrate than the file has) are left out.
/// </param>
public sealed record QualityOptionsResponse(IReadOnlyList<QualityOptionDto> Options);
