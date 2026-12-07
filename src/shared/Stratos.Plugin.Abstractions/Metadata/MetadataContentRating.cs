// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Metadata;

/// <summary>A content rating: the certification one country gave a title.</summary>
/// <param name="Country">The country, as an ISO 3166-1 alpha-2 code in upper case (<c>DE</c>, <c>US</c>).</param>
/// <param name="Certification">The certification exactly as the country writes it (<c>FSK 12</c>, <c>PG-13</c>).</param>
/// <param name="MinimumAge">
/// The youngest age the certification allows, in years, or <c>null</c> when it does not translate to an
/// age (the server then treats the title as unrated for that country).
/// </param>
public sealed record MetadataContentRating(string Country, string Certification, int? MinimumAge = null);
