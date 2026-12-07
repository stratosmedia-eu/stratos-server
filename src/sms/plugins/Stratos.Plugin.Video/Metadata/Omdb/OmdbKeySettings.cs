// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Net;
using Stratos.Core.Results;

namespace Stratos.Plugin.Video.Metadata.Omdb;

/// <summary>Lets the admin set the OMDb key in the server settings (VID-08.3b): checks a candidate with one call to OMDb.</summary>
/// <param name="client">The OMDb client.</param>
internal sealed class OmdbKeySettings(OmdbClient client) : IProviderKeySettings
{
    /// <inheritdoc/>
    public string ProviderId => OmdbClient.ProviderId;

    /// <inheritdoc/>
    public bool HasConfiguredKey => client.HasKey;

    /// <inheritdoc/>
    public Task<Result> CheckKeyAsync(string apiKey, CancellationToken cancellationToken = default) => client.CheckKeyAsync(apiKey, cancellationToken);
}
