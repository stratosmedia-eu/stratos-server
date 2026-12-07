// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Plugins;

/// <summary>
/// Records what happens to extensions. Core has no logging package; the host implements this with its logger.
/// </summary>
/// <remarks>Calls come from the thread that ran the extension, outside of any lock of the invoker.</remarks>
public interface IExtensionFailureLog
{
    /// <summary>Records that a call to an extension failed.</summary>
    /// <param name="extensionType">The concrete type of the extension.</param>
    /// <param name="kind">How the call failed.</param>
    /// <param name="exception">What the extension threw, or <c>null</c> for a timeout.</param>
    void CallFailed(Type extensionType, ExtensionFailureKind kind, Exception? exception);

    /// <summary>Records that the circuit of an extension changed state: it was quarantined, is being tried again, or recovered.</summary>
    /// <param name="extensionType">The concrete type of the extension.</param>
    /// <param name="state">The state it has now.</param>
    void CircuitChanged(Type extensionType, CircuitState state);
}
