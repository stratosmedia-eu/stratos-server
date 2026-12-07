// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Scanning;

/// <summary>A further file of an item whose grace period is over.</summary>
/// <param name="PartId">The row of the file.</param>
/// <param name="ItemId">The item the file belongs to.</param>
public readonly record struct MissingPart(Guid PartId, Guid ItemId);
