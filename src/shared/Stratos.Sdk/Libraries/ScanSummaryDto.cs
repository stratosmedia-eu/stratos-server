// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>What one finished library scan did.</summary>
/// <param name="Added">Items created for new files.</param>
/// <param name="Updated">Known files that changed, or that a full scan processed again.</param>
/// <param name="MarkedMissing">Items whose file was not found; they wait out the grace period.</param>
/// <param name="Returned">Items marked missing earlier whose file is back.</param>
/// <param name="Removed">Items deleted because their grace period ended.</param>
/// <param name="Unresolved">Files the plugin could not identify; they stay out of the library.</param>
/// <param name="OfflineRoots">Roots that could not be read or were held back; nothing in them changed.</param>
/// <param name="HeldBackRoots">The roots of <paramref name="OfflineRoots"/> held back by the mass-missing guard.</param>
public sealed record ScanSummaryDto(
    int Added,
    int Updated,
    int MarkedMissing,
    int Returned,
    int Removed,
    int Unresolved,
    IReadOnlyList<Guid> OfflineRoots,
    IReadOnlyList<Guid> HeldBackRoots);
