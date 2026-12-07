// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The body of <c>POST /Users/AuthenticateByName</c>: the route's request shape, written from the API description.</summary>
/// <param name="Username">The user name: the account's e-mail address, optionally <c>/Profile name</c> after it.</param>
/// <param name="Pw">The account's password.</param>
internal sealed record AuthenticateUserByName(string? Username = null, string? Pw = null)
{
    /// <summary>Returns a text form without the password.</summary>
    /// <returns>The user name.</returns>
    public override string ToString() => $"{nameof(AuthenticateUserByName)} {{ {nameof(Username)} = {Username}, {nameof(Pw)} = *** }}";
}
