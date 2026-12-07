// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Stratos.Core.Auth.SignIns;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.Sdk;

namespace Stratos.MediaServer.Tests.Identity;

/// <summary>
/// Tests for the EdDSA access tokens (AUTH-03): what the issuer writes, and that the bearer scheme of the real
/// host rejects every token it should. Each test sends a real request to an endpoint that requires a sign-in.
/// </summary>
public sealed class AccessTokenTests
{
    private const string SecurePath = "/test/secure";

    private static readonly DateTimeOffset _start = new(2026, 10, 12, 8, 0, 0, TimeSpan.Zero);

    private readonly Guid _accountId = Guid.CreateVersion7();
    private readonly Guid _profileId = Guid.CreateVersion7();
    private readonly Guid _sessionId = Guid.CreateVersion7();

    /// <summary>Verifies that a freshly issued token is accepted and carries the account, profile, role and session.</summary>
    [Fact]
    public async Task Issue_ValidRequest_IsAcceptedWithItsClaims()
    {
        // Arrange
        var (host, clock) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var token = running.IssueToken(Request());

        // Act
        var response = await running.GetAsync(token.Token);
        var claims = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        claims.Should().Contain(StratosClaims.Subject, _accountId.ToString("D"));
        claims.Should().Contain(StratosClaims.Profile, _profileId.ToString("D"));
        claims.Should().Contain(StratosClaims.Role, "accountAdmin");
        claims.Should().Contain(StratosClaims.Session, _sessionId.ToString("D"));
        token.ExpiresAt.Should().Be(clock.GetUtcNow().AddMinutes(15));
    }

    /// <summary>Verifies that a token issued before a profile is chosen has no <c>profile</c> claim.</summary>
    [Fact]
    public async Task Issue_NoProfile_LeavesOutTheProfileClaim()
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var token = running.IssueToken(Request() with { ProfileId = null });

        // Act
        var claims = await (await running.GetAsync(token.Token)).Content.ReadFromJsonAsync<Dictionary<string, string>>(TestContext.Current.CancellationToken);

        // Assert
        claims.Should().NotContainKey(StratosClaims.Profile);
    }

    /// <summary>Verifies that a request without a token is refused.</summary>
    [Fact]
    public async Task Request_NoToken_IsUnauthorized()
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);

        // Act
        var response = await running.GetAsync(null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json", "a 401 is answered as Problem Details, not an empty body");
    }

    /// <summary>Verifies the first negative case of the card: a payload changed after signing is rejected.</summary>
    [Fact]
    public async Task Request_TamperedPayload_IsUnauthorized()
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var parts = running.IssueToken(Request() with { Role = UserRole.Viewer }).Token.Split('.');
        var payload = JsonNode.Parse(Base64Url.DecodeFromChars(parts[1]))!.AsObject();
        payload[StratosClaims.Role] = "serverAdmin";
        var forged = $"{parts[0]}.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payload.ToJsonString()))}.{parts[2]}";

        // Act
        var response = await running.GetAsync(forged);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the second negative case: a token past its expiry (and the 30-second skew) is rejected.</summary>
    [Fact]
    public async Task Request_ExpiredToken_IsUnauthorized()
    {
        // Arrange
        var (host, clock) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var token = running.IssueToken(Request()).Token;
        clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(31));

        // Act
        var response = await running.GetAsync(token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies that the clock skew of 30 seconds is honoured: 20 seconds past the expiry still passes.</summary>
    [Fact]
    public async Task Request_ExpiredWithinSkew_IsAccepted()
    {
        // Arrange
        var (host, clock) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var token = running.IssueToken(Request()).Token;
        clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(20));

        // Act
        var response = await running.GetAsync(token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that a token whose start lies far in the future is rejected.</summary>
    [Fact]
    public async Task Request_NotYetValidToken_IsUnauthorized()
    {
        // Arrange
        var (host, clock) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        clock.Advance(TimeSpan.FromMinutes(10));
        var token = running.IssueToken(Request()).Token;
        clock.Advance(TimeSpan.FromMinutes(-10));

        // Act
        var response = await running.GetAsync(token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies the third negative case and the acceptance rule: a token that server B signed is rejected by server A.
    /// </summary>
    [Fact]
    public async Task Request_TokenOfAnotherServer_IsUnauthorized()
    {
        // Arrange
        var (hostA, _) = Create();
        var (hostB, _) = Create();
        using var _a = hostA;
        using var _b = hostB;
        await using var serverA = await StartAsync(hostA);
        await using var serverB = await StartAsync(hostB);
        var tokenOfB = serverB.IssueToken(Request()).Token;

        // Act
        var onB = await serverB.GetAsync(tokenOfB);
        var onA = await serverA.GetAsync(tokenOfB);

        // Assert
        onB.StatusCode.Should().Be(HttpStatusCode.OK, "the token is good on the server that issued it");
        onA.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies that a token carrying this server's ID and a signature by a different key is rejected, so the
    /// check does not rest on the issuer claim alone.
    /// </summary>
    [Fact]
    public async Task Request_RightIssuerWrongKey_IsUnauthorized()
    {
        // Arrange
        var (hostA, _) = Create();
        var (hostB, _) = Create();
        using var _a = hostA;
        using var _b = hostB;
        await using var serverA = await StartAsync(hostA);
        await using var serverB = await StartAsync(hostB);
        var token = Craft(serverB.Identity, issuer: serverA.Identity.Id.ToString("D"), audience: StratosClaims.Audience);

        // Act
        var response = await serverA.GetAsync(token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the fourth negative case: a token with <c>alg: none</c> and no signature is rejected.</summary>
    [Fact]
    public async Task Request_AlgNone_IsUnauthorized()
    {
        // Arrange
        var (host, clock) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var header = Base64Url.EncodeToString("""{"alg":"none","typ":"JWT"}"""u8);
        var body = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(ClaimsJson(running.Identity.Id.ToString("D"), clock)));

        // Act
        var withEmptySignature = await running.GetAsync($"{header}.{body}.");
        var withoutDot = await running.GetAsync($"{header}.{body}");

        // Assert
        withEmptySignature.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        withoutDot.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies that the algorithm cannot be swapped for a symmetric one: HS256 signed with the server's own
    /// public key as the secret is rejected (key confusion).
    /// </summary>
    [Fact]
    public async Task Request_Hs256WithPublicKeyAsSecret_IsUnauthorized()
    {
        // Arrange
        var (host, clock) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var secret = Base64Url.DecodeFromChars(running.Identity.PublicKey);
        var header = Base64Url.EncodeToString("""{"alg":"HS256","typ":"JWT"}"""u8);
        var body = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(ClaimsJson(running.Identity.Id.ToString("D"), clock)));
        var signature = HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes($"{header}.{body}"));
        var forged = $"{header}.{body}.{Base64Url.EncodeToString(signature)}";

        // Act
        var response = await running.GetAsync(forged);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies that a validly signed token for another audience, or from another issuer, is rejected.
    /// </summary>
    /// <param name="audience">The audience claim; <c>null</c> keeps the server's own.</param>
    /// <param name="issuer">The issuer claim; <c>null</c> keeps the server's own.</param>
    [Theory]
    [InlineData("someone-else", null)]
    [InlineData(null, "00000000-0000-0000-0000-000000000001")]
    public async Task Request_SignedWithWrongAudienceOrIssuer_IsUnauthorized(string? audience, string? issuer)
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var token = Craft(running.Identity, issuer ?? running.Identity.Id.ToString("D"), audience ?? StratosClaims.Audience);

        // Act
        var response = await running.GetAsync(token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Control for the two tests above: the hand-built token is accepted when key, issuer and audience are right, so
    /// those tests fail for the wrong key or audience and for no other reason.
    /// </summary>
    [Fact]
    public async Task Request_CraftedWithRightKeyIssuerAndAudience_IsAccepted()
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var token = Craft(running.Identity, running.Identity.Id.ToString("D"), StratosClaims.Audience);

        // Act
        var response = await running.GetAsync(token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies that a token without the millisecond claim counts as issued at the start of its <c>iat</c> second (SEC-R5, I2):
    /// when its profile's tokens are ended later in that same second, it is refused, not taken for newer than the end.
    /// </summary>
    [Fact]
    public async Task Request_TokenWithoutMillisecondsEndedInItsSecond_IsUnauthorized()
    {
        // Arrange
        var (host, clock) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var token = Craft(running.Identity, running.Identity.Id.ToString("D"), StratosClaims.Audience, _profileId);
        var before = await running.GetAsync(token);
        clock.Advance(TimeSpan.FromMilliseconds(500));

        // Act
        running.Revoked.EndProfileTokens(_profileId);
        var after = await running.GetAsync(token);

        // Assert
        before.StatusCode.Should().Be(HttpStatusCode.OK);
        after.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies that garbage in the header is refused rather than crashing the request.</summary>
    /// <param name="token">The value after <c>Bearer</c>.</param>
    [Theory]
    [InlineData("not-a-token")]
    [InlineData("a.b.c")]
    [InlineData("....")]
    public async Task Request_MalformedToken_IsUnauthorized(string token)
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);

        // Act
        var response = await running.GetAsync(token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the EdDSA signature has the length of an Ed25519 signature and the header names EdDSA.</summary>
    [Fact]
    public async Task Issue_ValidRequest_SignsWithEdDsa()
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);

        // Act
        var parts = running.IssueToken(Request()).Token.Split('.');
        var header = JsonNode.Parse(Base64Url.DecodeFromChars(parts[0]))!.AsObject();

        // Assert
        header["alg"]!.GetValue<string>().Should().Be("EdDSA");
        header["typ"]!.GetValue<string>().Should().Be("JWT");
        Base64Url.DecodeFromChars(parts[2]).Should().HaveCount(64);
    }

    /// <summary>
    /// Verifies that the header names the signing key (D-39, PQ-01): <c>kid</c> is the first 16 hexadecimal digits of the
    /// SHA-256 of the raw public key that <c>system/info</c> publishes.
    /// </summary>
    [Fact]
    public async Task Issue_ValidRequest_HeaderNamesTheKeyId()
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var expected = Convert.ToHexStringLower(SHA256.HashData(Base64Url.DecodeFromChars(running.Identity.PublicKey)))[..16];

        // Act
        var parts = running.IssueToken(Request()).Token.Split('.');
        var header = JsonNode.Parse(Base64Url.DecodeFromChars(parts[0]))!.AsObject();

        // Assert
        header["kid"]!.GetValue<string>().Should().Be(expected);
    }

    /// <summary>
    /// Verifies that a token signed with the server's own key but naming a key ID the server does not have is refused:
    /// the verifier picks the key by <c>(alg, kid)</c> and never tries every key.
    /// </summary>
    /// <param name="keyId">A key ID the server does not know (empty: the header has no <c>kid</c>).</param>
    [Theory]
    [InlineData("0123456789abcdef")]
    [InlineData("")]
    public async Task Request_UnknownKeyId_IsUnauthorized(string keyId)
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var token = Craft(running.Identity, running.Identity.Id.ToString("D"), StratosClaims.Audience, keyId: keyId);

        // Act
        var response = await running.GetAsync(token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies that a token issued before PQ-01, whose <c>kid</c> is the server's ID, is still accepted for the rest of
    /// its lifetime after an upgrade.
    /// </summary>
    [Fact]
    public async Task Request_KeyIdOfBeforePq01_IsAccepted()
    {
        // Arrange
        var (host, _) = Create();
        using var _ = host;
        await using var running = await StartAsync(host);
        var token = Craft(running.Identity, running.Identity.Id.ToString("D"), StratosClaims.Audience, keyId: running.Identity.Id.ToString("D"));

        // Act
        var response = await running.GetAsync(token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that the claim names clients and the Jellyfin layer read stay as they are (PQ-01 changes only the header).</summary>
    [Fact]
    public void StratosClaims_Names_AreUnchanged()
    {
        // Act
        string[] names = [StratosClaims.Subject, StratosClaims.Profile, StratosClaims.Role, StratosClaims.Session, StratosClaims.IssuedAtMs, StratosClaims.Audience, StratosClaims.TokenType];

        // Assert
        names.Should().Equal("sub", "profile", "role", "sid", "ims", "stratos-api", "JWT");
    }

    private static (TestHost Host, ManualTimeProvider Clock) Create()
    {
        var host = TestHost.Create();
        var clock = new ManualTimeProvider(_start);
        host.Builder.Services.AddSingleton<TimeProvider>(clock);
        return (host, clock);
    }

    private static async Task<Running> StartAsync(TestHost host)
    {
        var running = await host.StartAsync(app => app.MapGet(SecurePath, (ClaimsPrincipal user) =>
            user.Claims.ToDictionary(claim => claim.Type, claim => claim.Value)).RequireAuthorization());
        return new Running(running);
    }

    private AccessTokenRequest Request() => new(_accountId, _profileId, UserRole.AccountAdmin, _sessionId);

    private static string ClaimsJson(string issuer, TimeProvider clock) => new JsonObject
    {
        ["sub"] = Guid.NewGuid().ToString("D"),
        ["role"] = "serverAdmin",
        ["iss"] = issuer,
        ["aud"] = StratosClaims.Audience,
        ["iat"] = clock.GetUtcNow().ToUnixTimeSeconds(),
        ["exp"] = clock.GetUtcNow().AddMinutes(15).ToUnixTimeSeconds(),
    }.ToJsonString();

    // Without the millisecond claim (ims), as a token of an older server version would be.
    private static string Craft(IServerIdentity signer, string issuer, string audience, Guid? profileId = null, string? keyId = null)
    {
        var claims = new Dictionary<string, object> { [StratosClaims.Subject] = Guid.NewGuid().ToString("D"), [StratosClaims.Role] = "serverAdmin", [StratosClaims.Session] = Guid.NewGuid().ToString("D") };
        if (profileId is { } profile)
        {
            claims[StratosClaims.Profile] = profile.ToString("D");
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = _start.UtcDateTime,
            NotBefore = _start.UtcDateTime,
            Expires = _start.AddMinutes(15).UtcDateTime,
            Claims = claims,
            TokenType = StratosClaims.TokenType,
            SigningCredentials = new SigningCredentials(keyId is null ? new EdDsaSecurityKey(signer) : new EdDsaSecurityKey(signer, keyId), EdDsaSecurityKey.Algorithm),
        });
    }

    /// <summary>A started host with the helpers the tests share.</summary>
    private sealed class Running(RunningHost host) : IAsyncDisposable
    {
        public IServerIdentity Identity => host.App.Services.GetRequiredService<IServerIdentity>();

        public RevokedSignIns Revoked => host.App.Services.GetRequiredService<RevokedSignIns>();

        public IssuedAccessToken IssueToken(AccessTokenRequest request) =>
            host.App.Services.GetRequiredService<IAccessTokenIssuer>().Issue(request);

        public Task<HttpResponseMessage> GetAsync(string? bearer)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, SecurePath);
            if (bearer is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            }

            return host.Client.SendAsync(request);
        }

        public ValueTask DisposeAsync() => host.DisposeAsync();
    }
}
