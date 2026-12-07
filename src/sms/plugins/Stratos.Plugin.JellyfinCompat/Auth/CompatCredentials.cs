// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Http;
using Stratos.Core.Auth.SignIns;
using Stratos.Plugin.JellyfinCompat.Endpoints;

namespace Stratos.Plugin.JellyfinCompat.Auth;

/// <summary>
/// Reads what a Jellyfin app sends about itself and its token, in every form Jellyfin accepts (DECISIONS.md D-04): the
/// <c>Authorization: MediaBrowser …</c> header (or <c>X-Emby-Authorization</c>), <c>X-Emby-Token</c> /
/// <c>X-MediaBrowser-Token</c>, and the <c>api_key</c> / <c>ApiKey</c> query parameter, which apps put on stream and
/// socket URLs. Only the compat routes ever call this.
/// </summary>
internal static class CompatCredentials
{
    private static readonly string[] _authorizationHeaders = ["Authorization", "X-Emby-Authorization"];
    private static readonly string[] _tokenHeaders = ["X-Emby-Token", "X-MediaBrowser-Token"];
    private static readonly string[] _queryNames = ["api_key", "ApiKey"];

    /// <summary>Reads the token, the first form found in the order above.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The token, or <c>null</c> when the request carries none.</returns>
    public static string? ReadToken(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        foreach (var name in _authorizationHeaders)
        {
            if (MediaBrowserHeader(request, name) is { } header && CompatClient.ReadField(header, "Token") is { Length: > 0 } token)
            {
                return Uri.UnescapeDataString(token);
            }
        }

        foreach (var name in _tokenHeaders)
        {
            if (request.Headers[name].ToString() is { Length: > 0 } token)
            {
                return token;
            }
        }

        foreach (var name in _queryNames)
        {
            if (request.Query[name].ToString() is { Length: > 0 } token)
            {
                return token;
            }
        }

        return null;
    }

    /// <summary>Reads what the app says about its device, from the <c>MediaBrowser</c> header.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The device, with <c>null</c> parts for whatever the app did not send.</returns>
    public static CompatDevice ReadDevice(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        foreach (var name in _authorizationHeaders)
        {
            if (MediaBrowserHeader(request, name) is { } header)
            {
                return new CompatDevice(
                    Field(header, "DeviceId"),
                    Field(header, "Device"),
                    Field(header, "Client"),
                    Field(header, "Version"));
            }
        }

        return new CompatDevice(null, null, null, null);

        static string? Field(string header, string name) =>
            CompatClient.ReadField(header, name) is { } value ? CompatClient.Clean(value, 100) : null;
    }

    private static string? MediaBrowserHeader(HttpRequest request, string name)
    {
        var value = request.Headers[name].ToString();
        return value.StartsWith("MediaBrowser ", StringComparison.OrdinalIgnoreCase) || value.StartsWith("Emby ", StringComparison.OrdinalIgnoreCase)
            ? value
            : null;
    }
}
