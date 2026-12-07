// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Plugins;

/// <summary>How a call to an extension failed.</summary>
public enum ExtensionFailureKind
{
    /// <summary>The extension did not finish within the per-call timeout.</summary>
    Timeout,

    /// <summary>The extension threw an exception.</summary>
    Exception,
}
