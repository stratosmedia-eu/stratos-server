// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Scanning;

/// <summary>An item without a file that was deleted because nothing was left below it.</summary>
/// <param name="ItemId">The item it was.</param>
/// <param name="Kind">What it was (a series, a season).</param>
public sealed record RemovedContainer(Guid ItemId, ItemKind Kind);
