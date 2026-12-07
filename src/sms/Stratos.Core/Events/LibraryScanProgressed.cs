// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Libraries;

namespace Stratos.Core.Events;

/// <summary>A library scan moved on. Same shape as <see cref="ScanProgressDto"/> plus the time.</summary>
/// <param name="LibraryId">The identifier of the library being scanned.</param>
/// <param name="Phase">The stage the scan is in.</param>
/// <param name="Scanned">How many entries have been looked at so far.</param>
/// <param name="Total">How many there are, or <c>null</c> while still counting.</param>
/// <param name="OccurredAt">When it happened, in UTC.</param>
public sealed record LibraryScanProgressed(Guid LibraryId, ScanPhase Phase, int Scanned, int? Total, DateTimeOffset OccurredAt) : IDomainEvent;
