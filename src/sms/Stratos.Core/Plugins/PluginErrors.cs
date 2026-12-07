// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Plugins;

/// <summary>The errors of the plugin area. Codes start with <c>plugin.</c>.</summary>
/// <remarks>
/// The messages never repeat what a plugin threw: that text belongs to a third party and goes to the log.
/// </remarks>
public static class PluginErrors
{
    /// <summary>Gets the error for an extension that did not answer within the per-call timeout.</summary>
    public static Error ExtensionTimedOut { get; } = Error.Unexpected(
        "plugin.extensionTimedOut",
        "A plugin extension did not answer in time.");

    /// <summary>Gets the error for an extension that threw an exception.</summary>
    public static Error ExtensionFailed { get; } = Error.Unexpected(
        "plugin.extensionFailed",
        "A plugin extension failed.");

    /// <summary>Gets the error for a call that was refused because the extension is quarantined.</summary>
    public static Error ExtensionQuarantined { get; } = Error.Unexpected(
        "plugin.extensionQuarantined",
        "A plugin extension is quarantined after repeated failures and was not called.");
}
