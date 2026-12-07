// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>
/// The audio and subtitle tracks of one version of an item (GLOSSARY: version), taken from the probe data.
/// </summary>
/// <remarks>
/// The server probes the first file of an item only, so an item has at most one entry for now; the list on
/// <see cref="MediaItemDetailDto.Versions"/> is there so that clients need no change when further versions are probed.
/// </remarks>
public sealed record MediaVersionSummaryDto
{
    /// <summary>The label of the version, such as <c>Director's Cut</c>, when it has one.</summary>
    public string? Name { get; init; }

    /// <summary>The audio tracks, in file order.</summary>
    public IReadOnlyList<TrackSummaryDto> AudioTracks { get; init => field = value ?? []; } = [];

    /// <summary>The subtitle tracks inside the file and next to it, in file order, external ones last.</summary>
    public IReadOnlyList<TrackSummaryDto> SubtitleTracks { get; init => field = value ?? []; } = [];
}
