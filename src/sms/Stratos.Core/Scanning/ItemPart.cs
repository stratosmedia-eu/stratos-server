// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Scanning;

/// <summary>A further file of an item: a part of a split film, or another version of it (VID-06.3).</summary>
/// <param name="Id">The row of the file.</param>
/// <param name="ItemId">The item the file belongs to.</param>
/// <param name="RootId">The root the file is in.</param>
/// <param name="Path">The path of the file below the root (a <c>StoragePath</c>).</param>
/// <param name="PartNumber">The part (1-based) when the film is split over several files, or <c>null</c>.</param>
/// <param name="VersionName">The edition or version (<c>Director's Cut</c>), or <c>null</c>.</param>
/// <param name="SizeBytes">The size of the file.</param>
/// <param name="ModifiedAt">The modification time of the file, cut to microseconds.</param>
public sealed record ItemPart(Guid Id, Guid ItemId, Guid RootId, string Path, int? PartNumber, string? VersionName, long SizeBytes, DateTimeOffset ModifiedAt);
