// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Stratos.Core.Audit;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.AdminListener;

/// <summary>
/// Tests the three locks of remote administration (ADMNET-01d, DECISIONS.md D-37): the configuration setting, the
/// admin app's switch, and a second factor in the sign-in. Remote administration answers only with all three, and the
/// first request of such a sign-in is an audit event.
/// </summary>
public sealed class RemoteAdminTests
{
    // The test client is on loopback; a forwarding header that no trusted proxy sent makes it a caller from outside
    // the home network (RequestOrigin), as an internet client would be.
    private const string InternetClient = "203.0.113.7";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that an internet caller reaches an administration route only when all three locks are open.</summary>
    /// <param name="allowRemote">The configuration lock, <c>Stratos:Admin:AllowRemote</c>.</param>
    /// <param name="switchOn">The admin app's switch.</param>
    /// <param name="secondFactor">Whether the caller's sign-in passed a second factor.</param>
    /// <param name="expected">The answer of the administration port.</param>
    [Theory]
    [InlineData(false, false, false, HttpStatusCode.NotFound)]
    [InlineData(false, true, true, HttpStatusCode.NotFound)]
    [InlineData(true, false, true, HttpStatusCode.NotFound)]
    [InlineData(true, true, false, HttpStatusCode.NotFound)]
    [InlineData(true, true, true, HttpStatusCode.OK)]
    public async Task AdminRoute_InternetCaller_NeedsAllThreeLocks(bool allowRemote, bool switchOn, bool secondFactor, HttpStatusCode expected)
    {
        // Arrange
        using var host = TestHost.Create($"--Stratos:Admin:AllowRemote={allowRemote}");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var signedIn = await running.SignInAsAdminAsync(Cancel);
        using var local = AdminPortClient(running, signedIn.AccessToken);
        using (var switched = await local.PutAsJsonAsync("/api/v1/system/remote-admin", new SetRemoteAdminRequest(switchOn), StratosJson.Options, Cancel))
        {
            switched.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var remote = AdminPortClient(running, ReissueToken(running, signedIn.AccessToken, secondFactor));
        remote.DefaultRequestHeaders.Add("X-Forwarded-For", InternetClient);

        // Act
        using var response = await remote.GetAsync("/api/v1/system/outside-services", Cancel);

        // Assert: with AllowRemote off the gate answers before the sign-in is read, so nothing is recorded; otherwise the
        // signed-in caller's attempt is recorded, allowed or refused (ADMNET-01g.4).
        response.StatusCode.Should().Be(expected);
        AuditResult[] recorded = !allowRemote ? [] : expected == HttpStatusCode.OK ? [AuditResult.Success] : [AuditResult.Denied];
        var events = await AuditEntriesAsync(running);
        events.Where(each => each.EventType == AuditEventTypes.RemoteAdminSignIn).Select(each => each.Result).Should().Equal(recorded);
    }

    /// <summary>
    /// Verifies that refused requests of one signed-in remote caller are recorded once, with the reason and a truncated address
    /// (here the loopback peer: an untrusted forwarding header makes the caller remote but is not taken as its address), and an
    /// anonymous one not at all.
    /// </summary>
    [Fact]
    public async Task AdminRoute_RefusedRemoteSignIn_AuditedOnceWithReason()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Admin:AllowRemote=true");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var signedIn = await running.SignInAsAdminAsync(Cancel);
        using var remote = AdminPortClient(running, ReissueToken(running, signedIn.AccessToken, secondFactor: false));
        remote.DefaultRequestHeaders.Add("X-Forwarded-For", InternetClient);
        using var anonymous = AdminPortClient(running, accessToken: null);
        anonymous.DefaultRequestHeaders.Add("X-Forwarded-For", InternetClient);

        // Act
        using var first = await remote.GetAsync("/api/v1/system/outside-services", Cancel);
        using var second = await remote.GetAsync("/api/v1/plugins", Cancel);
        using var scanner = await anonymous.GetAsync("/api/v1/plugins", Cancel);

        // Assert
        (first.StatusCode, second.StatusCode, scanner.StatusCode).Should().Be((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound));
        var refused = (await AuditEntriesAsync(running)).Where(each => each.EventType == AuditEventTypes.RemoteAdminSignIn).ToArray();
        refused.Should().ContainSingle().Which.Should().Match<AuditEntryDraft>(
            each => each.Result == AuditResult.Denied && each.ReasonCode == "notServerAdminWithSecondFactor" && each.SourceIp != null && each.SourceIp.EndsWith(".0", StringComparison.Ordinal));
    }

    /// <summary>Verifies that a second request of the same remote sign-in is not audited again.</summary>
    [Fact]
    public async Task AdminRoute_TwoRequestsOfOneRemoteSignIn_AuditedOnce()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Admin:AllowRemote=true");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var signedIn = await running.SignInAsAdminAsync(Cancel);
        using var local = AdminPortClient(running, signedIn.AccessToken);
        (await local.PutAsJsonAsync("/api/v1/system/remote-admin", new SetRemoteAdminRequest(true), StratosJson.Options, Cancel)).Dispose();
        using var remote = AdminPortClient(running, ReissueToken(running, signedIn.AccessToken, secondFactor: true));
        remote.DefaultRequestHeaders.Add("X-Forwarded-For", InternetClient);

        // Act
        using var first = await remote.GetAsync("/api/v1/system/outside-services", Cancel);
        using var second = await remote.GetAsync("/api/v1/plugins", Cancel);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditEntriesAsync(running)).Count(each => each.EventType == AuditEventTypes.RemoteAdminSignIn).Should().Be(1);
    }

    /// <summary>
    /// Verifies ADMNET-01g.4: the tokens of a refresh and of a profile switch never carry the second factor, so a remote admin
    /// session ends with the access token the second-factor sign-in gave (the short session of D-37).
    /// </summary>
    [Fact]
    public async Task RefreshAndSwitchProfile_Tokens_CarryNoSecondFactor()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var signedIn = await running.SignInAsAdminAsync(Cancel);
        using var client = running.NewClient();

        // Act
        using var refreshed = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(signedIn.RefreshToken), StratosJson.Options, Cancel);
        var refreshedTokens = await refreshed.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        using var switchRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/profile") { Content = JsonContent.Create(new SwitchProfileRequest(signedIn.ProfileId ?? Guid.Empty), options: StratosJson.Options) };
        switchRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ReissueToken(running, signedIn.AccessToken, secondFactor: true));
        using var switched = await client.SendAsync(switchRequest, Cancel);
        var switchedTokens = await switched.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);

        // Assert
        (refreshed.StatusCode, switched.StatusCode).Should().Be((HttpStatusCode.OK, HttpStatusCode.OK));
        new JsonWebToken(refreshedTokens?.AccessToken ?? throw new InvalidOperationException("The refresh answered no token.")).TryGetPayloadValue<object>(StratosClaims.AuthenticationMethods, out _).Should().BeFalse();
        new JsonWebToken(switchedTokens?.AccessToken ?? throw new InvalidOperationException("The switch answered no token.")).TryGetPayloadValue<object>(StratosClaims.AuthenticationMethods, out _).Should().BeFalse();
    }

    /// <summary>
    /// Verifies that the API switches only the admin app's lock: the configuration lock stays as the configuration
    /// says, and the change is an audit event.
    /// </summary>
    [Fact]
    public async Task SetRemoteAdmin_SwitchOn_LeavesTheConfigurationLockAlone()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var signedIn = await running.SignInAsAdminAsync(Cancel);
        using var local = AdminPortClient(running, signedIn.AccessToken);

        // Act
        var before = await local.GetFromJsonAsync<RemoteAdminDto>("/api/v1/system/remote-admin", StratosJson.Options, Cancel);
        using var put = await local.PutAsJsonAsync("/api/v1/system/remote-admin", new SetRemoteAdminRequest(true), StratosJson.Options, Cancel);
        var after = await local.GetFromJsonAsync<RemoteAdminDto>("/api/v1/system/remote-admin", StratosJson.Options, Cancel);

        // Assert
        before.Should().Be(new RemoteAdminDto(false, false));
        after.Should().Be(new RemoteAdminDto(true, false));
        running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.AllowRemote.Should().BeFalse();
        (await AuditEntriesAsync(running)).Select(each => each.EventType).Should().Contain(AuditEventTypes.SettingChanged);
    }

    /// <summary>Verifies that an internet caller that fails a lock gets the same empty 404 without a token as with one: nothing shows an administration exists.</summary>
    [Fact]
    public async Task AdminRoute_InternetCallerWithoutToken_404NotChallenge()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Admin:AllowRemote=true");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        using var remote = AdminPortClient(running, accessToken: null);
        remote.DefaultRequestHeaders.Add("X-Forwarded-For", InternetClient);

        // Act
        using var response = await remote.GetAsync("/api/v1/system/outside-services", Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Headers.WwwAuthenticate.Should().BeEmpty();
    }

    private static HttpClient AdminPortClient(RunningHost running, string? accessToken)
    {
        var port = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        if (accessToken is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client;
    }

    // The same sign-in, with or without the second factor: until the sign-in asks for one (a later card), the test
    // issues the token the way that step will.
    private static string ReissueToken(RunningHost running, string accessToken, bool secondFactor)
    {
        var token = new JsonWebToken(accessToken);
        var request = new AccessTokenRequest(
            Guid.Parse(token.Subject),
            token.TryGetPayloadValue<string>(StratosClaims.Profile, out var profile) ? Guid.Parse(profile) : null,
            UserRole.ServerAdmin,
            Guid.Parse(token.GetPayloadValue<string>(StratosClaims.Session)),
            secondFactor);
        return running.App.Services.GetRequiredService<IAccessTokenIssuer>().Issue(request).Token;
    }

    private static async Task<AuditEntryDraft[]> AuditEntriesAsync(RunningHost running)
    {
        var entries = await running.App.Services.GetRequiredService<IAuditStore>().ReadPageAsync(0, 1000, Cancel);
        return [.. entries.Select(entry => entry.Draft)];
    }
}
