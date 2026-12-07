// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Plugins;

/// <summary>The limits <see cref="SafeExtensionInvoker"/> applies to every extension.</summary>
public sealed record ExtensionInvokerOptions
{
    /// <summary>Gets the longest a single call may take. The default is 30 seconds.</summary>
    public TimeSpan CallTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets how many failures in a row (timeouts and exceptions) quarantine an extension. The default is 5.
    /// A success resets the count.
    /// </summary>
    public int FailureThreshold { get; init; } = 5;

    /// <summary>
    /// Gets how long a quarantined extension is left alone before one trial call is let through.
    /// The default is 5 minutes.
    /// </summary>
    public TimeSpan CoolDown { get; init; } = TimeSpan.FromMinutes(5);
}
