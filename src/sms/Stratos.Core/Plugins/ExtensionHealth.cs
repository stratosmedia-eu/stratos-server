// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Plugins;

/// <summary>A snapshot of how one extension is doing, for the plugin list of the admin API.</summary>
/// <param name="ExtensionType">The concrete type of the extension.</param>
/// <param name="State">The state of its circuit breaker.</param>
/// <param name="ConsecutiveFailures">The failures in a row since the last success.</param>
/// <param name="LastFailure">How the most recent failure happened, or <c>null</c> when it has never failed.</param>
/// <param name="QuarantinedAt">When the circuit last opened, or <c>null</c> while it is closed.</param>
/// <param name="RetryAt">When a trial call is let through, or <c>null</c> while the circuit is closed.</param>
public sealed record ExtensionHealth(
    Type ExtensionType,
    CircuitState State,
    int ConsecutiveFailures,
    ExtensionFailureKind? LastFailure,
    DateTimeOffset? QuarantinedAt,
    DateTimeOffset? RetryAt);
