// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.Core.Results;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>Lets the admin set the TMDb key in the server settings (VID-02.1): checks a candidate key with one call to TMDb.</summary>
/// <param name="client">The TMDb client.</param>
/// <param name="options">The TMDb settings from the configuration.</param>
internal sealed class TmdbKeySettings(TmdbClient client, IOptions<TmdbOptions> options) : IProviderKeySettings
{
    /// <inheritdoc/>
    public string ProviderId => TmdbClient.ProviderId;

    /// <inheritdoc/>
    public bool HasConfiguredKey => !string.IsNullOrWhiteSpace(options.Value.ApiKey);

    /// <inheritdoc/>
    public Task<Result> CheckKeyAsync(string apiKey, CancellationToken cancellationToken = default) => client.CheckKeyAsync(apiKey, cancellationToken);
}
