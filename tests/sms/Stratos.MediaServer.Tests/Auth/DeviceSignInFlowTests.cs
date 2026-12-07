// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Auth.SecondFactors;
using Stratos.MediaServer.Identity.SecondFactors;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Auth;

/// <summary>
/// The device sign-in through the real host (AUTH-07, DECISIONS.md D-42): a TV asks, a signed-in phone looks at it and
/// approves it, the TV polls and gets working tokens; one use, expiry, slow-down, throttled wrong codes, refusal, and
/// the second factor on approval (D-34).
/// </summary>
public sealed class DeviceSignInFlowTests
{
    private const string Email = "ana@example.test";
    private const string Password = "Zelena-Jabuka-2026!";
    private const string ProbeUrl = "/test/signed-in";
    private static readonly DateTimeOffset _start = new(2026, 10, 24, 12, 0, 10, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the whole flow: the TV gets a code, the phone sees the TV's name and approves, the TV's next poll gets a
    /// refresh token and an access token that works, and a further poll with the same device code gets nothing.
    /// </summary>
    [Fact]
    public async Task DeviceCode_ApproveThenPoll_TvGetsWorkingTokensOnce()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var phone = await SignInPhoneAsync(running);
        var tv = await StartTvAsync(running);

        // Act
        using var check = await PostAsync(running, "/api/v1/auth/device/check", new DeviceSignInCheckRequest(tv.UserCode.ToLowerInvariant()), phone);
        var pending = await check.Content.ReadFromJsonAsync<DeviceSignInPendingDto>(StratosJson.Options, Cancel);
        using var approve = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true), phone);
        clock.Advance(TimeSpan.FromSeconds(5));
        var (status, tokens, _) = await PollAsync(running, tv.DeviceCode);
        clock.Advance(TimeSpan.FromSeconds(5));
        var (againStatus, _, againCode) = await PollAsync(running, tv.DeviceCode);

        // Assert
        check.StatusCode.Should().Be(HttpStatusCode.OK);
        pending!.DeviceName.Should().Be("Living room TV");
        pending.SecondFactorRequired.Should().BeFalse();
        approve.StatusCode.Should().Be(HttpStatusCode.NoContent);
        status.Should().Be(HttpStatusCode.OK);
        tokens!.RefreshToken.Should().NotBeNullOrEmpty();
        tokens.AccountId.Should().Be(phone.AccountId);
        (await ProbeAsync(running, tokens.AccessToken)).Should().Be(HttpStatusCode.OK);
        againStatus.Should().Be(HttpStatusCode.BadRequest);
        againCode.Should().Be("deviceSignIn.expiredToken");
    }

    /// <summary>
    /// Verifies that the approver is told when the waiting device is outside the home network (GAPS #125): an internet
    /// address and a CGNAT VPN address (D-37, ADMNET-01a) set <c>outsideHomeNetwork</c>, a home address omits the field,
    /// and approving still works (information only, never a block).
    /// </summary>
    /// <param name="forwardedFor">The address the TV's request claims to come from, through the trusted proxy.</param>
    /// <param name="outside">Whether the field is expected.</param>
    [Theory]
    [InlineData("203.0.113.9", true)]
    [InlineData("100.64.1.2", true)]
    [InlineData(null, false)]
    public async Task DeviceCode_Check_ReportsOutsideHomeNetworkOnlyWhenOutside(string? forwardedFor, bool outside)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var phone = await SignInPhoneAsync(running);
        using var start = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/device") { Content = JsonContent.Create(NewTvRequest(), options: StratosJson.Options) };
        if (forwardedFor is not null)
        {
            start.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        using var started = await running.Client.SendAsync(start, Cancel);
        var tv = (await started.Content.ReadFromJsonAsync<DeviceSignInStartResponse>(StratosJson.Options, Cancel))!;

        // Act
        using var check = await PostAsync(running, "/api/v1/auth/device/check", new DeviceSignInCheckRequest(tv.UserCode), phone);
        var body = await check.Content.ReadAsStringAsync(Cancel);
        using var approve = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true), phone);

        // Assert
        check.StatusCode.Should().Be(HttpStatusCode.OK);
        if (outside)
        {
            body.Should().Contain("\"outsideHomeNetwork\":true");
        }
        else
        {
            body.Should().NotContain("outsideHomeNetwork");
        }

        approve.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    /// <summary>Verifies the start answer: an XXXX-XXXX code, five minutes, a five-second interval, and no caching.</summary>
    [Fact]
    public async Task DeviceCode_Issue_ShowsShortCode_WithFiveMinuteExpiry()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/device", NewTvRequest(), StratosJson.Options, Cancel);
        var started = await response.Content.ReadFromJsonAsync<DeviceSignInStartResponse>(StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        started!.UserCode.Should().MatchRegex("^[BCDFGHJKLMNPQRSTVWXZ]{4}-[BCDFGHJKLMNPQRSTVWXZ]{4}$");
        started.ExpiresAt.Should().Be(_start.AddMinutes(5));
        started.IntervalMs.Should().Be(5000);
        DeviceSignInLink.Create(Guid.CreateVersion7(), started.UserCode).Should().NotContain(started.DeviceCode);
    }

    /// <summary>Verifies that a broken device record is refused before any code is handed out.</summary>
    [Fact]
    public async Task DeviceCode_DeviceWithoutName_Returns400()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        using var response = await running.Client.PostAsJsonAsync(
            "/api/v1/auth/device", new DeviceSignInStartRequest(new DeviceInfoDto(Guid.CreateVersion7(), " ", "SMP", "1.0")), StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodeOfAsync(response)).Should().Be("signIn.deviceInvalid");
    }

    /// <summary>Verifies that a code approved once cannot be approved again (by the same or another sign-in).</summary>
    [Fact]
    public async Task DeviceCode_Approve_OnceOnly()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var phone = await SignInPhoneAsync(running);
        var tv = await StartTvAsync(running);
        using var first = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true), phone);

        // Act
        using var second = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true), phone);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CodeOfAsync(second)).Should().Be("deviceSignIn.userCodeNotFound");
    }

    /// <summary>Verifies that after five minutes the approval and the poll are both refused.</summary>
    [Fact]
    public async Task DeviceCode_AfterExpiry_IsRefused()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var phone = await SignInPhoneAsync(running);
        var tv = await StartTvAsync(running);
        clock.Advance(TimeSpan.FromMinutes(5));

        // Act
        using var approve = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true), phone);
        var (status, _, code) = await PollAsync(running, tv.DeviceCode);

        // Assert
        approve.StatusCode.Should().Be(HttpStatusCode.NotFound);
        status.Should().Be(HttpStatusCode.BadRequest);
        code.Should().Be("deviceSignIn.expiredToken");
    }

    /// <summary>Verifies the poll answers: pending after the interval, slow-down (429) when polled too soon.</summary>
    [Fact]
    public async Task DeviceCode_Poll_RateLimited_ReturnsSlowDown()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var tv = await StartTvAsync(running);
        clock.Advance(TimeSpan.FromSeconds(5));

        // Act
        var (pendingStatus, _, pendingCode) = await PollAsync(running, tv.DeviceCode);
        var (fastStatus, _, fastCode) = await PollAsync(running, tv.DeviceCode);

        // Assert
        pendingStatus.Should().Be(HttpStatusCode.BadRequest);
        pendingCode.Should().Be("deviceSignIn.authorizationPending");
        fastStatus.Should().Be(HttpStatusCode.TooManyRequests);
        fastCode.Should().Be("deviceSignIn.slowDown");
    }

    /// <summary>Verifies that wrong user codes are slowed down like wrong passwords: after five, even the right code waits.</summary>
    [Fact]
    public async Task DeviceCode_UserCodeEntry_Throttled()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var phone = await SignInPhoneAsync(running);
        var tv = await StartTvAsync(running);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await PostAsync(running, "/api/v1/auth/device/check", new DeviceSignInCheckRequest("ZZZZ-ZZZZ"), phone);
            wrong.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        // Act
        using var right = await PostAsync(running, "/api/v1/auth/device/check", new DeviceSignInCheckRequest(tv.UserCode), phone);

        // Assert
        right.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await CodeOfAsync(right)).Should().Be("auth.tooManyAttempts");
    }

    /// <summary>Verifies that a refusal reaches the TV as access denied, and that no sign-in follows.</summary>
    [Fact]
    public async Task DeviceCode_Refused_TvGetsAccessDenied()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var phone = await SignInPhoneAsync(running);
        var tv = await StartTvAsync(running);

        // Act
        using var refuse = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: false), phone);
        clock.Advance(TimeSpan.FromSeconds(5));
        var (status, _, code) = await PollAsync(running, tv.DeviceCode);

        // Assert
        refuse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        status.Should().Be(HttpStatusCode.Forbidden);
        code.Should().Be("deviceSignIn.accessDenied");
    }

    /// <summary>
    /// Verifies the second factor on approval (D-34): an account with an authenticator app cannot approve with its sign-in
    /// alone, nor with a wrong code; the right code approves; refusing needs no code.
    /// </summary>
    [Fact]
    public async Task DeviceCode_Approval_WithSecondFactor_Required_WhenAccountHasOne()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var phone = await SignInPhoneAsync(running);
        var secret = (await running.App.Services.GetRequiredService<TotpService>().EnrolAsync(phone.AccountId, Cancel)).Value;
        var tv = await StartTvAsync(running);

        // Act
        using var check = await PostAsync(running, "/api/v1/auth/device/check", new DeviceSignInCheckRequest(tv.UserCode), phone);
        using var withoutCode = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true), phone);
        using var wrongCode = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true, WrongCode(secret, clock)), phone);
        using var rightCode = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true, CodeNow(secret, clock)), phone);
        clock.Advance(TimeSpan.FromSeconds(5));
        var (status, tokens, _) = await PollAsync(running, tv.DeviceCode);

        // Assert
        (await check.Content.ReadFromJsonAsync<DeviceSignInPendingDto>(StratosJson.Options, Cancel))!.SecondFactorRequired.Should().BeTrue();
        withoutCode.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeOfAsync(withoutCode)).Should().Be("deviceSignIn.secondFactorRequired");
        wrongCode.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeOfAsync(wrongCode)).Should().Be("deviceSignIn.secondFactorInvalid");
        rightCode.StatusCode.Should().Be(HttpStatusCode.NoContent);
        status.Should().Be(HttpStatusCode.OK);
        tokens!.RefreshToken.Should().NotBeNullOrEmpty();
    }

    /// <summary>Verifies that looking at or approving a device needs a signed-in caller.</summary>
    [Fact]
    public async Task DeviceCode_ApproveWithoutSignIn_Returns401()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var tv = await StartTvAsync(running);

        // Act
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true), StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies the review fix: a TV gets an account-wide sign-in, so only an account admin may look at or answer it. A kid
    /// profile and a sign-in with no profile chosen yet are refused (403), whatever the code.
    /// </summary>
    [Fact]
    public async Task DeviceCode_KidProfileOrNoProfile_CannotApprove()
    {
        // Arrange
        using var host = TestHost.Create();
        var clock = new ManualTimeProvider(_start);
        await using var running = await StartAsync(host, clock);
        var firstSignIn = await SignInPhoneAsync(running);
        // PROF-12: the admin profile needs a PIN before the account can have a kids profile; setting it ends this sign-in's profile.
        using var adminPin = await PutAsync(running, $"/api/v1/accounts/me/profiles/{firstSignIn.ProfileId}/pin", new SetProfilePinRequest("7392"), firstSignIn);
        adminPin.StatusCode.Should().Be(HttpStatusCode.NoContent);
        clock.Advance(TimeSpan.FromSeconds(1));
        var pinned = await SignInPhoneAsync(running);
        using var adminChosen = await PostAsync(running, "/api/v1/auth/profile", new SwitchProfileRequest(firstSignIn.ProfileId!.Value, "7392"), pinned);
        var admin = (await adminChosen.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
        using var created = await PostAsync(running, "/api/v1/accounts/me/profiles", new CreateProfileRequest("Kid", IsKid: true), admin);
        var kidProfile = (await created.Content.ReadFromJsonAsync<ProfileDto>(StratosJson.Options, Cancel))!;
        var noProfile = await SignInPhoneAsync(running);
        // PROF-12: with a kids profile every profile needs a PIN before it opens. The first kids profile also ended the
        // admin's sign-in on its PIN-less profile, so the first PIN is set with the sign-in that has no profile yet.
        using var firstPin = await PutAsync(running, $"/api/v1/accounts/me/profiles/{kidProfile.Id}/pin/first", new SetProfilePinRequest("4821"), noProfile);
        firstPin.StatusCode.Should().Be(HttpStatusCode.NoContent);
        clock.Advance(TimeSpan.FromSeconds(1)); // a new PIN ends the profile's earlier tokens to the millisecond
        using var switched = await PostAsync(running, "/api/v1/auth/profile", new SwitchProfileRequest(kidProfile.Id, "4821"), noProfile);
        var kid = (await switched.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
        var tv = await StartTvAsync(running);

        // Act
        using var kidCheck = await PostAsync(running, "/api/v1/auth/device/check", new DeviceSignInCheckRequest(tv.UserCode), kid);
        using var kidApprove = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true), kid);
        using var kidRefuse = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: false), kid);
        using var noProfileApprove = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true), noProfile);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        noProfile.ProfileId.Should().BeNull("the account has two profiles now");
        kid.ProfileId.Should().Be(kidProfile.Id);
        kidCheck.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        kidApprove.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        kidRefuse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        noProfileApprove.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// Verifies the review fix for code guessing: ten wrong authenticator codes lock approving for the account, even the
    /// right code is then refused, and a password sign-in unlocks it.
    /// </summary>
    [Fact]
    public async Task DeviceCode_TenWrongSecondFactorCodes_LockUntilPasswordSignIn()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var phone = await SignInPhoneAsync(running);
        var secret = (await running.App.Services.GetRequiredService<TotpService>().EnrolAsync(phone.AccountId, Cancel)).Value;
        var tv = await StartTvAsync(running);
        string? lastCode = null;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            // Past the sign-in throttle's delay (16 s before the tenth try), so that only the lock decides; ten tries stay
            // inside the TV request's five minutes.
            clock.Advance(TimeSpan.FromSeconds(20));
            using var wrong = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true, WrongCode(secret, clock)), phone);
            lastCode = await CodeOfAsync(wrong);
        }

        clock.Advance(TimeSpan.FromSeconds(61));
        tv = await StartTvAsync(running);

        // Act
        using var lockedRight = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true, CodeNow(secret, clock)), phone);
        var again = await SignInPhoneAsync(running);
        using var unlocked = await PostAsync(running, "/api/v1/auth/device/approve", new DeviceSignInApprovalRequest(tv.UserCode, Allow: true, CodeNow(secret, clock)), again);

        // Assert
        lastCode.Should().Be("deviceSignIn.secondFactorLocked");
        lockedRight.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeOfAsync(lockedRight)).Should().Be("deviceSignIn.secondFactorLocked");
        unlocked.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    /// <summary>
    /// Verifies the per-address limit on polls (device-poll, AUTH-07b): over the limit an address gets the plain 429 of the
    /// rate limiter, whatever device code it sends, while another address still polls.
    /// </summary>
    [Fact]
    public async Task DeviceCode_PollFloodFromOneAddress_IsRateLimited()
    {
        // Arrange
        // The test client comes from loopback; trusting it as the proxy gives each forwarded address its own partition.
        using var host = TestHost.Create("--Stratos:Security:DevicePollPermitPerMinute=2", "--Stratos:Network:TrustedProxies:0=127.0.0.1", "--Stratos:Network:TrustedProxies:1=::1");
        host.Builder.Services.AddSingleton<TimeProvider>(new ManualTimeProvider(_start));
        await using var running = await host.StartAsync(cancellationToken: Cancel);

        // Act
        var statuses = new List<HttpStatusCode>();
        for (var poll = 0; poll < 3; poll++)
        {
            using var response = await PollFromAsync(running, "203.0.113.7", "guessed-device-code-" + poll);
            statuses.Add(response.StatusCode);
        }

        using var other = await PollFromAsync(running, "203.0.113.8", "guessed-device-code");

        // Assert
        statuses.Should().Equal(HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.TooManyRequests);
        other.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodeOfAsync(other)).Should().Be("deviceSignIn.expiredToken");
    }

    private static async Task<HttpResponseMessage> PollFromAsync(RunningHost running, string forwardedFor, string deviceCode)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/device/token")
        {
            Content = JsonContent.Create(new DeviceSignInTokenRequest(deviceCode), options: StratosJson.Options),
        };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await running.Client.SendAsync(request, Cancel);
    }

    /// <summary>Verifies that the server lists the feature for clients (PRAC-01).</summary>
    [Fact]
    public async Task Capabilities_Always_ListAuthDevice()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        var document = await running.Client.GetFromJsonAsync<CapabilitiesDto>("/api/v1/system/capabilities", StratosJson.Options, Cancel);

        // Assert
        document!.Capabilities.Should().Contain(CapabilityNames.AuthDevice);
    }

    private static DeviceSignInStartRequest NewTvRequest() =>
        new(new DeviceInfoDto(Guid.CreateVersion7(), "Living room TV", "Stratos Media Player", "0.1.0"));

    private static async Task<RunningHost> StartAsync(TestHost host, TimeProvider clock)
    {
        host.Builder.Services.AddSingleton(clock);
        var running = await host.StartAsync(
            app => app.MapGet(ProbeUrl, () => Results.Ok()).RequireAuthorization(),
            Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        var setup = new SetupAdminRequest(Email, Password, "Ana", "UTC", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr", "hr");
        (await running.Client.PostAsJsonAsync("/api/v1/setup/admin", setup, StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        return running;
    }

    private static async Task<TokenResponse> SignInPhoneAsync(RunningHost running)
    {
        var request = new SignInRequest(Email, Password, new DeviceInfoDto(Guid.CreateVersion7(), "Ana's phone", "Stratos Media Player", "0.1.0"));
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", request, StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
    }

    private static async Task<DeviceSignInStartResponse> StartTvAsync(RunningHost running)
    {
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/device", NewTvRequest(), StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<DeviceSignInStartResponse>(StratosJson.Options, Cancel))!;
    }

    private static async Task<HttpResponseMessage> PutAsync<T>(RunningHost running, string url, T body, TokenResponse signedIn)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body, options: StratosJson.Options) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", signedIn.AccessToken);
        return await running.Client.SendAsync(request, Cancel);
    }

    private static async Task<HttpResponseMessage> PostAsync<T>(RunningHost running, string url, T body, TokenResponse signedIn)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: StratosJson.Options) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", signedIn.AccessToken);
        return await running.Client.SendAsync(request, Cancel);
    }

    private static async Task<(HttpStatusCode Status, TokenResponse? Tokens, string? Code)> PollAsync(RunningHost running, string deviceCode)
    {
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/device/token", new DeviceSignInTokenRequest(deviceCode), StratosJson.Options, Cancel);
        return response.StatusCode == HttpStatusCode.OK
            ? (response.StatusCode, await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel), null)
            : (response.StatusCode, null, await CodeOfAsync(response));
    }

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        return problem?.Extensions is { } extensions && extensions.TryGetValue("code", out var code) ? code.GetString() : null;
    }

    private static async Task<HttpStatusCode> ProbeAsync(RunningHost running, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ProbeUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await running.Client.SendAsync(request, Cancel);
        return response.StatusCode;
    }

    private static string CodeNow(string base32Secret, TimeProvider clock) =>
        Totp.Code(Decode(base32Secret), Totp.StepAt(clock.GetUtcNow()));

    private static string WrongCode(string base32Secret, TimeProvider clock)
    {
        var right = int.Parse(CodeNow(base32Secret, clock), System.Globalization.CultureInfo.InvariantCulture);
        return ((right + 500_000) % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] Decode(string text)
    {
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var character in text)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(character, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }

        return [.. bytes];
    }
}
