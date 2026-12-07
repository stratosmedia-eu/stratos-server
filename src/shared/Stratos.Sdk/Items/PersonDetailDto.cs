// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>A person's record (VID-08.2c): what the person page shows. The filmography is <c>GET /api/v1/people/{id}/credits</c>.</summary>
/// <param name="Id">The person.</param>
/// <param name="Name">The name.</param>
/// <param name="Biography">The biography, in the language the server fetched; omitted when unknown.</param>
/// <param name="BirthDate">The birth date; omitted when unknown.</param>
/// <param name="DeathDate">The death date; omitted when the person is alive or unknown.</param>
/// <param name="Birthplace">The place of birth; omitted when unknown.</param>
/// <param name="MainDepartment">The main department, such as <c>Acting</c>; omitted when unknown.</param>
/// <param name="ExternalIds">The identifiers per source (<c>tmdb</c>, <c>imdb</c>, <c>tvdb</c>); omitted when none.</param>
/// <param name="SocialLinks">The person's social pages, as links only: a client opens one only when the viewer chooses (D-25); omitted when none.</param>
public sealed record PersonDetailDto(
    Guid Id,
    string Name,
    string? Biography = null,
    DateOnly? BirthDate = null,
    DateOnly? DeathDate = null,
    string? Birthplace = null,
    string? MainDepartment = null,
    IReadOnlyDictionary<string, string>? ExternalIds = null,
    IReadOnlyList<string>? SocialLinks = null);
