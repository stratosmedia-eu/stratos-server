// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Tests;

/// <summary>A clock that shows the time a test gives it.</summary>
/// <param name="utcNow">The time the clock starts at.</param>
internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    /// <summary>Gets or sets the time the clock shows.</summary>
    public DateTimeOffset UtcNow { get; set; } = utcNow;

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => UtcNow;
}
