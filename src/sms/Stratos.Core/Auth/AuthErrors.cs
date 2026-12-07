// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Auth;

/// <summary>The errors of sign-in and authorization. Codes start with <c>auth.</c>.</summary>
/// <remarks>
/// The messages are deliberately vague: they never say whether an account exists or which part of
/// the credentials was wrong (security.md).
/// </remarks>
public static class AuthErrors
{
    /// <summary>Gets the error for a sign-in with an unknown e-mail address or a wrong password.</summary>
    public static Error InvalidCredentials { get; } = Error.Unauthorized(
        "auth.invalidCredentials",
        "The e-mail address or password is incorrect.");

    /// <summary>Gets the error for an access or refresh token that is malformed, revoked, or not signed by this server.</summary>
    public static Error InvalidToken { get; } = Error.Unauthorized(
        "auth.invalidToken",
        "The token is not valid.");

    /// <summary>Gets the error for an access or refresh token whose lifetime is over.</summary>
    public static Error TokenExpired { get; } = Error.Unauthorized(
        "auth.tokenExpired",
        "The token has expired.");

    /// <summary>Gets the error for a request without any credentials.</summary>
    public static Error NotAuthenticated { get; } = Error.Unauthorized(
        "auth.notAuthenticated",
        "Sign in to do this.");

    /// <summary>Gets the error for a sign-in attempt that comes too soon after several failed ones (DECISIONS.md D-16: a delay, never a lockout).</summary>
    public static Error TooManyAttempts { get; } = Error.RateLimited(
        "auth.tooManyAttempts",
        "Too many failed sign-ins. Wait a moment and try again.");

    /// <summary>
    /// Gets the error for a correct sign-in from outside the home network to an account that may only sign in at home
    /// (NET1-04). The endpoints answer it exactly like <see cref="InvalidCredentials"/>, so a guesser outside learns
    /// nothing; the server's log names it.
    /// </summary>
    public static Error RemoteSignInNotAllowed { get; } = Error.Unauthorized(
        "auth.remoteSignInNotAllowed",
        "This account can sign in only on the home network.");

    /// <summary>Gets the error for a signed-in caller whose role does not allow the operation.</summary>
    public static Error Forbidden { get; } = Error.Forbidden(
        "auth.forbidden",
        "You are not allowed to do this.");
}
