// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.MediaServer.Plugins;

/// <summary>The <see cref="IDomainProviderCatalog"/> of the host: answers from the plugin catalog, which is fixed until a restart.</summary>
/// <param name="catalog">The plugins of this server with their state.</param>
internal sealed class DomainProviderCatalog(PluginCatalog catalog) : IDomainProviderCatalog
{
    /// <inheritdoc/>
    public string? FindProviderId(MediaType mediaType) => catalog.Plugins
        .Where(plugin => plugin.State == PluginState.Enabled
            && plugin.Descriptor.Kind == PluginKind.DomainProvider
            && plugin.Descriptor.MediaType == mediaType)
        .Select(plugin => plugin.Descriptor.Id)
        .FirstOrDefault();
}
