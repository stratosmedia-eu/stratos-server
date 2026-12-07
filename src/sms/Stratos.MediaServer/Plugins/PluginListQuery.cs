// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Plugins;
using Stratos.Sdk.Plugins;

namespace Stratos.MediaServer.Plugins;

/// <summary>Answers <c>GET /api/v1/plugins</c>: a read model, no domain entities.</summary>
/// <param name="catalog">The plugins of this server and their state.</param>
/// <param name="quarantine">The health of the extensions that have failed.</param>
internal sealed class PluginListQuery(PluginCatalog catalog, IExtensionQuarantine quarantine)
{
    /// <summary>Lists every plugin with its state and its failing or quarantined extensions.</summary>
    /// <returns>The plugins, ordered by identifier.</returns>
    public IReadOnlyList<PluginDto> Get()
    {
        // An extension belongs to the plugin whose assembly holds its type.
        var unhealthy = quarantine.GetUnhealthy().ToLookup(health => health.ExtensionType.Assembly);
        return
        [
            .. catalog.Plugins.Select(plugin => new PluginDto(
                plugin.Descriptor.Id,
                plugin.Descriptor.DisplayName,
                plugin.Descriptor.Version,
                plugin.Descriptor.Kind,
                plugin.State,
                plugin.State == PluginState.Enabled
                    ? [.. unhealthy[plugin.Assembly].Select(ToDto).OrderBy(health => health.Extension, StringComparer.Ordinal)]
                    : [],
                plugin.Descriptor.MediaType)),
        ];
    }

    private static ExtensionHealthDto ToDto(ExtensionHealth health) =>
        new(
            health.ExtensionType.FullName ?? health.ExtensionType.Name,
            health.State switch
            {
                CircuitState.Open => ExtensionHealthState.Quarantined,
                CircuitState.HalfOpen => ExtensionHealthState.Retrying,
                _ => ExtensionHealthState.Failing,
            },
            health.ConsecutiveFailures,
            health.QuarantinedAt,
            health.RetryAt);
}
