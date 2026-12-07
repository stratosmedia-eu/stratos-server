// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>One storage place (a folder or share) with every library root that is in it (LIB-10).</summary>
/// <param name="Kind">The kind of storage.</param>
/// <param name="Location">The place: the folder, or the share address.</param>
/// <param name="Roots">The roots in the place, by library name.</param>
public sealed record StoragePlaceDto(StorageKind Kind, string Location, IReadOnlyList<StorageRootHealthDto> Roots);
