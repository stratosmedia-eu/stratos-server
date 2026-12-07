// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Sdk.Server;

/// <summary>
/// An outside service the server is set up to contact, as <c>GET /api/v1/system/outside-services</c> lists it (D-25).
/// Clients show the translated <see cref="PurposeKey"/>, then the English <see cref="Purpose"/> fallback when they do not know the key.
/// </summary>
/// <param name="Key">A stable key such as <c>tmdb</c>, <c>musicbrainz</c>, <c>lrclib</c>, <c>podcast-feeds</c> or <c>orbit</c>.</param>
/// <param name="Name">The service's name.</param>
/// <param name="Enabled">Whether the server contacts it now. A service that is switched off, or lacks its key, is listed too, so the admin sees what could be on.</param>
/// <param name="Hosts">The host names the server connects to, such as <c>api.themoviedb.org</c>. Empty when they are not fixed (feed addresses are typed by people).</param>
public sealed record OutsideServiceDto(string Key, string Name, bool Enabled, IReadOnlyList<string> Hosts)
{
    /// <summary>A stable, dotted string-catalogue key clients can translate.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PurposeKey { get; init; }

    /// <summary>English fallback text for clients that do not have <see cref="PurposeKey"/> in their catalogue.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Purpose { get; init; }
}
