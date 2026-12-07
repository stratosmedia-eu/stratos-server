// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;

namespace Stratos.MediaServer.Security;

/// <summary>Rejects a <see cref="SecurityOptions"/> that would silently weaken or break the policy.</summary>
internal sealed class SecurityOptionsValidator : IValidateOptions<SecurityOptions>
{
    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, SecurityOptions options)
    {
        var failures = new List<string>();
        foreach (var origin in options.CorsAllowedOrigins)
        {
            if (!IsOrigin(origin))
            {
                failures.Add($"{SecurityOptions.SectionName}:CorsAllowedOrigins has '{origin}'; each entry must be an origin such as https://tv.example.org (scheme, host, optional port; no path, no wildcard).");
            }
        }

        if (options.AuthPermitPerMinute < 1)
        {
            failures.Add($"{SecurityOptions.SectionName}:AuthPermitPerMinute is {options.AuthPermitPerMinute}; it must be at least 1.");
        }

        if (options.RemoteAuthPermitPerMinute < 1)
        {
            failures.Add($"{SecurityOptions.SectionName}:RemoteAuthPermitPerMinute is {options.RemoteAuthPermitPerMinute}; it must be at least 1.");
        }

        if (options.DevicePollPermitPerMinute < 1)
        {
            failures.Add($"{SecurityOptions.SectionName}:DevicePollPermitPerMinute is {options.DevicePollPermitPerMinute}; it must be at least 1.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsOrigin(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && uri.PathAndQuery == "/"
        && !value.EndsWith('/')
        && string.IsNullOrEmpty(uri.UserInfo)
        && !value.Contains('*', StringComparison.Ordinal);
}
