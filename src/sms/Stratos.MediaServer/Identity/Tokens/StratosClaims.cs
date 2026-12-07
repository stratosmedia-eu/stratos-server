// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>The names of the claims in a Stratos access token (security.md "JWT Tokens"), and its fixed values.</summary>
internal static class StratosClaims
{
    /// <summary>The account the token was issued to (a UUID).</summary>
    public const string Subject = "sub";

    /// <summary>The profile that is active, when one has been chosen (a UUID). Absent before a profile is picked.</summary>
    public const string Profile = "profile";

    /// <summary>The account's role, as the camelCase name of <c>UserRole</c> (<c>"serverAdmin"</c>).</summary>
    public const string Role = "role";

    /// <summary>The sign-in the token belongs to: the refresh-token family (a UUID). Revoking the family ends this token early.</summary>
    public const string Session = "sid";

    /// <summary>The authentication methods of the sign-in (RFC 8176): <c>pwd</c>, plus <see cref="SecondFactorMethod"/> after a second factor.</summary>
    public const string AuthenticationMethods = "amr";

    /// <summary>The <see cref="AuthenticationMethods"/> value of a one-time code from an authenticator app (RFC 8176).</summary>
    public const string SecondFactorMethod = "otp";

    /// <summary>
    /// When the token was issued, in Unix milliseconds: <c>iat</c> has whole seconds only, too coarse to tell a token
    /// from just before a profile's tokens were ended from one just after (SEC-R4, M1). Only the server reads it.
    /// </summary>
    public const string IssuedAtMs = "ims";

    /// <summary>The audience of every access token the server issues.</summary>
    public const string Audience = "stratos-api";

    /// <summary>The <c>typ</c> header of an access token.</summary>
    public const string TokenType = "JWT";
}
