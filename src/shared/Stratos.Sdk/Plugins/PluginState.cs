// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Plugins;

/// <summary>
/// Whether a plugin takes part in the running server. The state is fixed at start-up: changing it means
/// changing the configuration and restarting the server.
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<PluginState>))]
public enum PluginState
{
    /// <summary>The plugin's services are registered and in use.</summary>
    Enabled,

    /// <summary>The plugin is switched off in the configuration. None of its services are registered.</summary>
    Disabled,

    /// <summary>
    /// The plugin is a domain provider, and the configuration selects another plugin as the domain provider
    /// of its media type. None of its services are registered.
    /// </summary>
    Replaced,
}
