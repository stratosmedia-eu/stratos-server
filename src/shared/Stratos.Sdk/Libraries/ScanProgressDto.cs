// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>
/// The progress of a library scan. The payload of the <c>LibraryScanProgress</c> hub event.
/// </summary>
/// <param name="LibraryId">The library being scanned.</param>
/// <param name="Phase">The stage the scan is in.</param>
/// <param name="Scanned">The number of items finished in the current stage.</param>
/// <param name="Total">
/// The number of items the current stage has to handle. Omitted while it is not known yet, for
/// example during discovery.
/// </param>
public sealed record ScanProgressDto(Guid LibraryId, ScanPhase Phase, int Scanned, int? Total = null);
