// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The body of <c>POST /api/v1/auth/refresh</c>: trades a refresh token for a new token pair.
/// </summary>
/// <param name="RefreshToken">
/// The refresh token from the last <see cref="TokenResponse"/>. Omitted by web clients, whose refresh
/// token travels in an HttpOnly cookie.
/// </param>
/// <remarks>
/// A refresh token works once. Using it again revokes every token of that device.
/// <see cref="ToString"/> leaves the token out.
/// </remarks>
public sealed record RefreshRequest(string? RefreshToken = null)
{
    /// <summary>Returns a text form without the token.</summary>
    /// <returns>The record's name and whether a token is present.</returns>
    public override string ToString()
        => $"{nameof(RefreshRequest)} {{ {nameof(RefreshToken)} = {(RefreshToken is null ? "(none)" : "***")} }}";
}
