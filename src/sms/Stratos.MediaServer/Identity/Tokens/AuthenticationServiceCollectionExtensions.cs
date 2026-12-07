// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Stratos.Core.Auth.SignIns;
using Stratos.MediaServer.Realtime;
using Stratos.MediaServer.Security;

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>Registers access-token issuing and the JWT bearer authentication that checks them.</summary>
internal static class AuthenticationServiceCollectionExtensions
{
    /// <summary>The clock skew allowed when a token's lifetime is checked (AUTH-03.3).</summary>
    internal static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Registers <see cref="IAccessTokenIssuer"/> and the bearer scheme: only <c>EdDSA</c>, only this server's key,
    /// only this server as issuer, only the <c>stratos-api</c> audience.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <remarks>
    /// Claims keep their JWT names (<c>sub</c>, <c>role</c>) instead of being mapped to the long Microsoft URIs.
    /// A token from another server fails twice: its signature does not verify with this server's key, and its
    /// issuer is another server's ID. A token whose <c>(alg, kid)</c> header names no key of this server is refused
    /// before its signature is checked. A token whose sign-in ended recently (<see cref="RevokedSignIns"/>) is refused.
    /// </remarks>
    public static IServiceCollection AddStratosAuthentication(this IServiceCollection services)
    {
        services.AddSingleton<IAccessTokenIssuer, AccessTokenIssuer>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddAuthorization(AuthPolicies.Add);

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IServerIdentity, TimeProvider>((options, identity, clock) =>
            {
                var verificationKeys = new TokenVerificationKeys(identity);
                options.MapInboundClaims = false;

                // A token of a sign-in that ended (sign-out, a reused refresh token) stops working at once, not when it
                // expires; a token without a sign-in is not one of ours.
                options.Events = new JwtBearerEvents
                {
                    // Browsers cannot set a header on a WebSocket: SignalR clients send the token as ?access_token=, and
                    // only for the hub. Nowhere else is a token in the query accepted. The request lines that would quote
                    // it are kept out of the log (LoggingExtensions).
                    OnMessageReceived = context =>
                    {
                        if (context.Request.Path.StartsWithSegments(StratosHub.Path, StringComparison.OrdinalIgnoreCase)
                            && context.Request.Query.TryGetValue("access_token", out var token))
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                    OnTokenValidated = context =>
                    {
                        // Also a token for a profile its sign-in has left since (a new PIN, a deleted or demoted profile, SEC-R4 M1).
                        var revoked = context.HttpContext.RequestServices.GetRequiredService<RevokedSignIns>();
                        var profileId = Guid.TryParse(context.Principal?.FindFirst(StratosClaims.Profile)?.Value, out var profile) ? profile : (Guid?)null;
                        if (!Guid.TryParse(context.Principal?.FindFirst(StratosClaims.Session)?.Value, out var signInId)
                            || context.SecurityToken is not JsonWebToken token
                            || revoked.Contains(signInId, profileId, IssuedAt(token)))
                        {
                            context.Fail("The sign-in of this token has ended.");
                        }

                        return Task.CompletedTask;
                    },
                };
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = identity.Id.ToString("D"),
                    ValidateAudience = true,
                    ValidAudience = StratosClaims.Audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [EdDsaSecurityKey.Algorithm],
                    ValidTypes = [StratosClaims.TokenType],
                    ClockSkew = ClockSkew,
                    // Only a key the server knows under the token's (alg, kid) pair; never "try every key" (D-39, PQ-01).
                    IssuerSigningKeys = verificationKeys.Keys,
                    IssuerSigningKeyResolver = (_, token, kid, _) => verificationKeys.Find((token as JsonWebToken)?.Alg, kid),
                    TryAllIssuerSigningKeys = false,
                    CryptoProviderFactory = EdDsaCryptoProviderFactory.Instance,
                    NameClaimType = StratosClaims.Subject,
                    RoleClaimType = StratosClaims.Role,
                    LifetimeValidator = (notBefore, expires, _, parameters) => IsWithinLifetime(clock.GetUtcNow(), notBefore, expires, parameters.ClockSkew),
                };
            });
        return services;
    }

    /// <summary>
    /// When a token was issued, to the millisecond (<see cref="StratosClaims.IssuedAtMs"/>). A token without that claim
    /// counts as issued at the start of its <c>iat</c> second, so it is never taken for newer than it is: one issued in
    /// the same second as its profile's tokens were ended is refused (SEC-R5, I2).
    /// </summary>
    private static DateTimeOffset IssuedAt(JsonWebToken token) =>
        token.TryGetPayloadValue<long>(StratosClaims.IssuedAtMs, out var milliseconds)
            ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
            : new DateTimeOffset(DateTime.SpecifyKind(token.IssuedAt, DateTimeKind.Utc));

    /// <summary>Checks <c>nbf</c> and <c>exp</c> against the injected clock, with the clock skew on both sides.</summary>
    private static bool IsWithinLifetime(DateTimeOffset now, DateTime? notBefore, DateTime? expires, TimeSpan skew) =>
        expires is { } end
        && now <= new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Utc)) + skew
        && (notBefore is not { } start || now >= new DateTimeOffset(DateTime.SpecifyKind(start, DateTimeKind.Utc)) - skew);
}
