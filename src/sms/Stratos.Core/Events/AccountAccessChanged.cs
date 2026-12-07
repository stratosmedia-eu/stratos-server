// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>
/// What an account's profiles may see changed: the account's library access, a rating group (its values, its members or its
/// removal), or a profile or the account was deleted. Open hub connections of the account end on it and reconnect with the
/// new access (GAPS #66).
/// </summary>
/// <param name="AccountId">The account whose access changed.</param>
/// <param name="OccurredAt">When it changed (UTC).</param>
public sealed record AccountAccessChanged(Guid AccountId, DateTimeOffset OccurredAt) : IDomainEvent;
