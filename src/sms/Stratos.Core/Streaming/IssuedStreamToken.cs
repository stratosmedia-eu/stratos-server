// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming;

/// <summary>A stream token just issued, for the query of a stream URL.</summary>
/// <param name="Token">The token, URL-safe as it is. A secret: <see cref="ToString"/> leaves it out.</param>
/// <param name="ExpiresAt">When it stops working; a client reads it to know when to ask for a new URL.</param>
public sealed record IssuedStreamToken(string Token, DateTimeOffset ExpiresAt)
{
    /// <summary>Describes the token without the token itself, so it never ends up in a log.</summary>
    /// <returns>The expiry and a placeholder.</returns>
    public override string ToString() => $"{nameof(IssuedStreamToken)} {{ {nameof(ExpiresAt)} = {ExpiresAt:O}, {nameof(Token)} = *** }}";
}
