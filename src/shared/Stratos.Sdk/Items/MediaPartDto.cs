// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>One playable file of a film split over several files.</summary>
/// <param name="Id">The UUID accepted by the playback and progress routes.</param>
/// <param name="DurationMs">The file's running time in milliseconds, when probed.</param>
public sealed record MediaPartDto(Guid Id, long? DurationMs = null);
