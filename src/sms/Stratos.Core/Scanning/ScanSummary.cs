// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Scanning;

/// <summary>What one library scan did.</summary>
/// <param name="Added">Items created for new files (parents such as a series not counted).</param>
/// <param name="Updated">Known files that changed, or that a full scan sent through the pipeline again.</param>
/// <param name="MarkedMissing">Items whose file was not found; they wait out the grace period.</param>
/// <param name="Returned">Items marked missing earlier whose file is back.</param>
/// <param name="Removed">Items deleted because their grace period ended, parents left empty included.</param>
/// <param name="Unresolved">Files the plugin picked but could not tell what they are; they stay out of the library.</param>
/// <param name="OfflineRoots">Roots that could not be read, or that the mass-missing guard held back; nothing in them changed.</param>
/// <param name="HeldBackRoots">The roots of <paramref name="OfflineRoots"/> that were held back by the mass-missing guard.</param>
/// <param name="Skipped">
/// Entries left out because their path is longer than <see cref="Storage.StoragePath.MaxLength"/> characters. They are
/// never inspected, so a file this long is never parsed (GAPS #24).
/// </param>
/// <param name="SkippedPaths">One shortened path per skipped entry (see <see cref="LibraryScanService"/>), for the log.</param>
public sealed record ScanSummary(
    int Added,
    int Updated,
    int MarkedMissing,
    int Returned,
    int Removed,
    int Unresolved,
    IReadOnlyList<Guid> OfflineRoots,
    IReadOnlyList<Guid> HeldBackRoots,
    int Skipped,
    IReadOnlyList<string> SkippedPaths);
