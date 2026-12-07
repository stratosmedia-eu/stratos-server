// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>Something a person should be told about in the apps (SEAMS-01; in-app notifications).</summary>
/// <param name="AccountId">The account to tell, or <c>null</c> for the server admins.</param>
/// <param name="ProfileId">The one profile to tell, or <c>null</c> for every profile of the account.</param>
/// <param name="Kind">What happened, as a stable name the apps translate (for example <c>itemAvailable</c>).</param>
/// <param name="SubjectId">The item, library or job the notification is about, if any.</param>
/// <param name="OccurredAt">The time the event happened, in UTC.</param>
/// <remarks>Nothing publishes it yet: the notifications card does.</remarks>
public sealed record Notification(Guid? AccountId, Guid? ProfileId, string Kind, Guid? SubjectId, DateTimeOffset OccurredAt) : IDomainEvent;
