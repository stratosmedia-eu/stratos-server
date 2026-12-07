// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Ids;

/// <summary>
/// Creates UUIDv7 identifiers whose timestamp comes from a <see cref="TimeProvider"/>, so tests control it.
/// </summary>
/// <param name="timeProvider">The clock that supplies the timestamp part of each identifier.</param>
public sealed class UuidV7Generator(TimeProvider timeProvider) : IIdGenerator
{
    /// <inheritdoc/>
    public Guid NewId() => Guid.CreateVersion7(timeProvider.GetUtcNow());
}
