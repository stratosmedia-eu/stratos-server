// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Scanning;

/// <summary>A file of a root as the last scan left it: the main file of an item, or one of its further files (VID-06.3).</summary>
/// <param name="ItemId">The item the file belongs to.</param>
/// <param name="Path">The path of the file below the root (a <c>StoragePath</c>).</param>
/// <param name="SizeBytes">The size the scan saw, or <c>null</c> when the scan never recorded the file (an item added another way).</param>
/// <param name="ModifiedAt">The modification time the scan saw, in microseconds, or <c>null</c> like <paramref name="SizeBytes"/>.</param>
/// <param name="MissingSince">When a scan first did not find the file, or <c>null</c> while it is there.</param>
/// <param name="PartId">The row of the further file, or <c>null</c> for the main file of the item (the one in <c>media_items.path</c>).</param>
public sealed record ScannedFile(Guid ItemId, string Path, long? SizeBytes, DateTimeOffset? ModifiedAt, DateTimeOffset? MissingSince, Guid? PartId = null);
