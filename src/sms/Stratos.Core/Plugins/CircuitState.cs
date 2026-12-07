// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Plugins;

/// <summary>The state of the circuit breaker that guards one extension.</summary>
public enum CircuitState
{
    /// <summary>The extension is healthy: calls go through.</summary>
    Closed,

    /// <summary>The extension is quarantined: calls are refused until the cool-down has passed.</summary>
    Open,

    /// <summary>The cool-down has passed: one trial call decides whether the extension comes back.</summary>
    HalfOpen,
}
