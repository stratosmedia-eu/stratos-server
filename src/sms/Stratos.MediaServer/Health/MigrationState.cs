// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Health;

/// <summary>Remembers whether the start-up migrations have finished, for <c>/health/ready</c>.</summary>
internal sealed class MigrationState
{
    private volatile bool _completed;

    /// <summary>Gets a value indicating whether the database schema is up to date.</summary>
    public bool IsCompleted => _completed;

    /// <summary>Records that the migrations have finished.</summary>
    public void MarkCompleted() => _completed = true;
}
