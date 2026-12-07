// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Libraries;

namespace Stratos.Core.Scanning;

/// <summary>An item that still needs a stage of the scan pipeline (LIB-03.2).</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Stage">The stage it needs next.</param>
/// <param name="Attempts">How often that stage already failed for it.</param>
public sealed record PendingStage(Guid ItemId, ScanPhase Stage, int Attempts);
