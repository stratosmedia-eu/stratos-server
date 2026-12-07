// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>
/// A scan found a root offline and changed nothing in it (D-11, LIB-03.6). The admin alert: SSM shows it, the log
/// records it.
/// </summary>
/// <param name="LibraryId">The library of the root.</param>
/// <param name="RootId">The root.</param>
/// <param name="Location">The location of the root, for the alert text. Never with credentials.</param>
/// <param name="HeldBack">
/// <c>true</c> when the root could be read but looked emptied (the mass-missing guard); <c>false</c> when it could not
/// be read at all.
/// </param>
/// <param name="MissingCount">How many known items the scan did not find (held back only; 0 otherwise).</param>
/// <param name="KnownCount">How many items the root had (held back only; 0 otherwise).</param>
/// <param name="OccurredAt">When it happened, in UTC.</param>
public sealed record LibraryRootOffline(
    Guid LibraryId,
    Guid RootId,
    string Location,
    bool HeldBack,
    int MissingCount,
    int KnownCount,
    DateTimeOffset OccurredAt) : IDomainEvent;
