// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>The server's default country for content ratings.</summary>
/// <param name="Country">The upper-case ISO 3166-1 alpha-2 country code, or <c>null</c> when unset.</param>
public sealed record RatingCountrySettingDto(string? Country = null);
