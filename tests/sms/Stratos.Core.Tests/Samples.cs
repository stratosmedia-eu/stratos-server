// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests;

/// <summary>Valid building blocks for entity tests, so each test spells out only what it is about.</summary>
internal static class Samples
{
    /// <summary>A fixed point in time, in UTC.</summary>
    public static readonly DateTimeOffset Now = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Creates a new UUIDv7.</summary>
    /// <returns>The identifier.</returns>
    public static Guid NewId() => Guid.CreateVersion7();

    /// <summary>Creates a valid local root.</summary>
    /// <param name="location">The absolute path of the root.</param>
    /// <returns>The root.</returns>
    public static LibraryRoot Root(string location = "/media/movies") =>
        LibraryRoot.Create(NewId(), StorageKind.Local, location).Value;

    /// <summary>Creates a valid profile.</summary>
    /// <param name="name">The display name.</param>
    /// <param name="isAccountAdmin">Whether the profile is an account admin.</param>
    /// <returns>The profile.</returns>
    public static Profile Profile(string name = "Ana", bool isAccountAdmin = true) =>
        Core.Accounts.Profile.Create(NewId(), NewId(), name, Now, isAccountAdmin: isAccountAdmin).Value;

    /// <summary>Creates a valid content rating.</summary>
    /// <param name="country">The two-letter country code.</param>
    /// <param name="certification">The certification.</param>
    /// <param name="minimumAge">The normalized minimum age.</param>
    /// <returns>The rating.</returns>
    public static ContentRating Rating(string country = "US", string certification = "PG-13", int? minimumAge = 13) =>
        ContentRating.Create(country, certification, minimumAge).Value;
}
