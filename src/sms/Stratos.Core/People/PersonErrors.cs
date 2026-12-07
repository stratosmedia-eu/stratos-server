// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.People;

/// <summary>The errors of the person page (VID-08.2c).</summary>
public static class PersonErrors
{
    /// <summary>No person the profile may see has this id.</summary>
    /// <param name="personId">The id asked for.</param>
    /// <returns>The error.</returns>
    public static Error NotFound(Guid personId) => Error.NotFound("person.notFound", $"No person with ID '{personId}' is visible.");
}
