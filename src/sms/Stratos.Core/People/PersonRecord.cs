// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.People;

/// <summary>A person's record as stored (VID-08.2c). <paramref name="FetchedAt"/> is when the record came from the metadata source; <c>null</c> when it never did.</summary>
/// <param name="Id">The person.</param>
/// <param name="Name">The name.</param>
/// <param name="Biography">The biography, if known.</param>
/// <param name="BirthDate">The birth date, if known.</param>
/// <param name="DeathDate">The death date, if known.</param>
/// <param name="Birthplace">The place of birth, if known.</param>
/// <param name="MainDepartment">The main department, if known.</param>
/// <param name="ExternalIds">The identifiers per source, such as <c>tmdb</c>.</param>
/// <param name="SocialLinks">The social pages, as links.</param>
/// <param name="FetchedAt">When the record was last fetched; <c>null</c> when never.</param>
public sealed record PersonRecord(
    Guid Id,
    string Name,
    string? Biography,
    DateOnly? BirthDate,
    DateOnly? DeathDate,
    string? Birthplace,
    string? MainDepartment,
    IReadOnlyDictionary<string, string> ExternalIds,
    IReadOnlyList<string> SocialLinks,
    DateTimeOffset? FetchedAt);
