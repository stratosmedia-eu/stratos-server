// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Plugins;

namespace Stratos.Core.Tests.Plugins;

/// <summary>A failure log that discards everything.</summary>
internal sealed class NullExtensionFailureLog : IExtensionFailureLog
{
    /// <inheritdoc/>
    public void CallFailed(Type extensionType, ExtensionFailureKind kind, Exception? exception)
    {
    }

    /// <inheritdoc/>
    public void CircuitChanged(Type extensionType, CircuitState state)
    {
    }
}
