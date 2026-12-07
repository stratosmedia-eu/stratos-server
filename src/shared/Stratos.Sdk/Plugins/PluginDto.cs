// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Plugins;

/// <summary>One plugin of the server, as <c>GET /api/v1/plugins</c> lists it.</summary>
/// <param name="Id">The plugin's identifier, for example <c>video</c>. Also its key in the configuration (<c>Plugins:&lt;id&gt;</c>).</param>
/// <param name="DisplayName">The name shown to people.</param>
/// <param name="Version">The plugin's version (Semantic Versioning 2.0.0).</param>
/// <param name="Kind">Whether the plugin owns a media type or extends the server.</param>
/// <param name="State">Whether the plugin takes part in the running server.</param>
/// <param name="UnhealthyExtensions">
/// The plugin's extensions that are failing or in quarantine. Empty when all of them work.
/// </param>
/// <param name="MediaType">The media type a domain provider owns; absent for a plugin not tied to one.</param>
public sealed record PluginDto(
    string Id,
    string DisplayName,
    string Version,
    PluginKind Kind,
    PluginState State,
    IReadOnlyList<ExtensionHealthDto> UnhealthyExtensions,
    MediaType? MediaType = null);
