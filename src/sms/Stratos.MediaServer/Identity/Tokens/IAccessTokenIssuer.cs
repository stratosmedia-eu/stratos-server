// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>Issues short-lived access tokens signed with the server's Ed25519 key.</summary>
internal interface IAccessTokenIssuer
{
    /// <summary>Gets how long an access token is valid.</summary>
    TimeSpan Lifetime { get; }

    /// <summary>Issues an access token.</summary>
    /// <param name="request">What the token states about its holder.</param>
    /// <returns>The signed token and its expiry.</returns>
    IssuedAccessToken Issue(AccessTokenRequest request);
}
