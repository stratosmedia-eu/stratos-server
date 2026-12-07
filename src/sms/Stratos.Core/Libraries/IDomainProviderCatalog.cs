// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Libraries;

/// <summary>
/// Knows which plugin is the enabled domain provider of each media type (D-03). The host implements it over its plugin
/// catalog; Core only asks.
/// </summary>
public interface IDomainProviderCatalog
{
    /// <summary>Finds the enabled domain provider of a media type.</summary>
    /// <param name="mediaType">The media type.</param>
    /// <returns>The identifier of the plugin, or <c>null</c> when no enabled plugin handles the media type.</returns>
    string? FindProviderId(MediaType mediaType);
}
