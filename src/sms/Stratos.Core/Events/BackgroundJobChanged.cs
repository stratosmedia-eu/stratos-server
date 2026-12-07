// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Jobs;

namespace Stratos.Core.Events;

/// <summary>A background job started, made progress, or ended (TRK-01): sent live to server admins.</summary>
/// <param name="Job">The job as it now is, with its progress.</param>
/// <param name="OccurredAt">When it changed.</param>
public sealed record BackgroundJobChanged(BackgroundJobDto Job, DateTimeOffset OccurredAt) : IDomainEvent;
