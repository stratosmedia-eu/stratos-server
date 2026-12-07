// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;

namespace Stratos.MediaServer.Network;

/// <summary>Rejects a <see cref="NetworkOptions"/> with an entry the server could not use, so start-up stops with its name.</summary>
internal sealed class NetworkOptionsValidator : IValidateOptions<NetworkOptions>
{
    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, NetworkOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        foreach (var entry in options.TrustedProxies)
        {
            if (!TrustedProxies.TryParse(entry, out _))
            {
                failures.Add($"{NetworkOptions.SectionName}:TrustedProxies has '{entry}'; each entry must be an IP address (192.168.1.2) or a network (172.18.0.0/16, without host bits).");
            }
        }

        if (!Enum.IsDefined(options.ForwardedHeader))
        {
            failures.Add($"{NetworkOptions.SectionName}:ForwardedHeader must be XForwarded or Forwarded.");
        }

        foreach (var url in options.ExternalUrls)
        {
            if (!IsExternalUrl(url))
            {
                failures.Add($"{NetworkOptions.SectionName}:ExternalUrls has '{url}'; each entry must be an http or https address such as https://media.example.org (no user name, query, or fragment).");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsExternalUrl(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && string.IsNullOrEmpty(uri.UserInfo)
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment);
}
