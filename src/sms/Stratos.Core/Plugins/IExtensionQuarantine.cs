// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Plugins;

/// <summary>Tells which extensions are quarantined and why.</summary>
public interface IExtensionQuarantine
{
    /// <summary>
    /// Gets whether calls to the extension are being refused right now: its circuit is open and the
    /// cool-down has not passed, or the trial call is still running. An extension that has never failed
    /// is not quarantined.
    /// </summary>
    /// <param name="extensionType">The concrete type of the extension.</param>
    /// <returns><c>true</c> when a call would be refused.</returns>
    bool IsQuarantined(Type extensionType);

    /// <summary>Gets a snapshot of every extension that has failed at least once and is not healthy again.</summary>
    /// <remarks>
    /// An extension whose cool-down has passed still shows as <see cref="CircuitState.Open"/> here until the
    /// next call lets the trial through, because the state only changes when a call arrives.
    /// </remarks>
    /// <returns>The extensions with a failure count above zero or an open circuit, in no particular order.</returns>
    IReadOnlyList<ExtensionHealth> GetUnhealthy();
}
