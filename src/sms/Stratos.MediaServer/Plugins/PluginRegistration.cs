// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;
using Stratos.Plugin.Abstractions;
using Stratos.Sdk.Plugins;

namespace Stratos.MediaServer.Plugins;

/// <summary>One plugin of this server and the state the configuration gave it at start-up.</summary>
/// <param name="Plugin">The plugin instance.</param>
/// <param name="Descriptor">The plugin's descriptor, read once.</param>
/// <param name="State">Whether the plugin takes part in the running server.</param>
internal sealed record PluginRegistration(IStratosPlugin Plugin, PluginDescriptor Descriptor, PluginState State)
{
    /// <summary>Gets the assembly the plugin lives in. Its extensions and migrations are found through it.</summary>
    public Assembly Assembly => Plugin.GetType().Assembly;
}
