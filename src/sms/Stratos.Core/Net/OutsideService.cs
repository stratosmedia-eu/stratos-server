// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Net;

/// <summary>An outside service the server is set up to contact (D-25), for the admin's "outside services" view.</summary>
/// <param name="Key">A stable identifier such as <c>tmdb</c>.</param>
/// <param name="Name">The service's name.</param>
/// <param name="Enabled">Whether the server contacts it now.</param>
/// <param name="Hosts">The host names it connects to; empty when they are not fixed.</param>
public sealed record OutsideService(string Key, string Name, bool Enabled, IReadOnlyList<string> Hosts)
{
    /// <summary>A stable, dotted string-catalogue key clients can translate, or <see langword="null"/> when none is available.</summary>
    public string? PurposeKey { get; init; }

    /// <summary>English fallback text for clients that do not have <see cref="PurposeKey"/> in their catalogue.</summary>
    public string? Purpose { get; init; }

    /// <summary>Reads the host name out of a configured address.</summary>
    /// <param name="address">An absolute address such as <c>https://api.themoviedb.org/3/</c>; may be <see langword="null"/>.</param>
    /// <returns>The host name, or <see langword="null"/> when the address is empty or not absolute.</returns>
    public static string? HostOf(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host) ? uri.Host : null;

    /// <summary>Builds the host list from configured addresses: hosts only, without duplicates and in the order given.</summary>
    /// <param name="addresses">The configured addresses; an empty or invalid one is skipped.</param>
    /// <returns>The distinct host names.</returns>
    public static IReadOnlyList<string> HostsOf(params string?[] addresses) =>
        [.. addresses.Select(HostOf).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
}
