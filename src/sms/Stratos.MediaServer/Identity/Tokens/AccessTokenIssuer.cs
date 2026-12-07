// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>
/// Issues access tokens: <c>alg: EdDSA</c>, issuer = the server's ID, audience <c>stratos-api</c>, a
/// 15-minute lifetime (api-conventions.md "Authentication").
/// </summary>
internal sealed class AccessTokenIssuer(IServerIdentity identity, TimeProvider clock) : IAccessTokenIssuer
{
    private static readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    private readonly EdDsaSecurityKey _key = new(identity);

    /// <inheritdoc/>
    public TimeSpan Lifetime => TimeSpan.FromMinutes(15);

    /// <inheritdoc/>
    public IssuedAccessToken Issue(AccessTokenRequest request)
    {
        var now = clock.GetUtcNow();
        var expiresAt = now + Lifetime;

        var claims = new Dictionary<string, object>
        {
            [StratosClaims.Subject] = request.AccountId.ToString("D"),
            [StratosClaims.Role] = JsonNamingPolicy.CamelCase.ConvertName(request.Role.ToString()),
            [StratosClaims.Session] = request.SessionId.ToString("D"),
            [StratosClaims.IssuedAtMs] = now.ToUnixTimeMilliseconds(),
        };
        if (request.ProfileId is { } profileId)
        {
            claims[StratosClaims.Profile] = profileId.ToString("D");
        }

        if (request.SecondFactor)
        {
            claims[StratosClaims.AuthenticationMethods] = new[] { "pwd", StratosClaims.SecondFactorMethod };
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = identity.Id.ToString("D"),
            Audience = StratosClaims.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Claims = claims,
            TokenType = StratosClaims.TokenType,
            SigningCredentials = new SigningCredentials(_key, EdDsaSecurityKey.Algorithm),
        };

        return new IssuedAccessToken(_handler.CreateToken(descriptor), expiresAt);
    }
}
