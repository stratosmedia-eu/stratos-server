// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Invites;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Invites;

/// <summary>
/// The invite flow through the real host (PROF-01 acceptance): make, list, redeem once, the same answer for every code
/// that does not work, withdraw, and the rate limit on redeeming.
/// </summary>
public sealed class InviteEndpointTests
{
    private const string Password = "Plava-Kruska-2026!";
    private static readonly DateTimeOffset _start = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that a server admin's invite comes back with the code and a link that carries it after <c>#</c>, is not
    /// cached, and appears in the list as pending without the code.
    /// </summary>
    [Fact]
    public async Task Create_GuestInvite_ReturnsTheCodeOnceAndListsItPending()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsAdminAsync(host);

        // Act
        using var response = await running.Client.PostAsJsonAsync("/api/v1/invites", new CreateInviteRequest(Note: "For Marko"), StratosJson.Options, Cancel);
        var created = (await response.Content.ReadFromJsonAsync<InviteCreatedDto>(StratosJson.Options, Cancel))!;
        var listJson = await running.Client.GetStringAsync("/api/v1/invites", Cancel);
        var list = await running.Client.GetFromJsonAsync<PagedResult<InviteDto>>("/api/v1/invites", StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        created.Link.Should().EndWith("/invite#" + created.Code);
        created.Link.Should().NotContain("?");
        created.Invite.Status.Should().Be(InviteStatus.Pending);
        created.Invite.MaxConcurrentStreams.Should().Be(5);
        created.Invite.ExpiresAt.Should().Be(_start.AddDays(7));
        created.Invite.LibraryIds.Should().BeEmpty();
        list!.Items.Should().ContainSingle(each => each.Id == created.Invite.Id && each.Note == "For Marko");
        listJson.Should().NotContain(created.Code);
    }

    /// <summary>
    /// Verifies a redeem: 201 with the new account, which signs in with its own e-mail address and password, has what the
    /// invite granted, and the invite is redeemed.
    /// </summary>
    [Fact]
    public async Task Redeem_WorkingCode_CreatesAnAccountThatSignsIn()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsAdminAsync(host);
        var created = await CreateAsync(running, new CreateInviteRequest(IsHousehold: true));
        using var anonymous = Anonymous(running);

        // Act
        using var redeemed = await anonymous.PostAsJsonAsync("/api/v1/invites/redeem", Redeem(created.Code, "marko@example.test"), StratosJson.Options, Cancel);
        var answer = (await redeemed.Content.ReadFromJsonAsync<InviteRedeemedDto>(StratosJson.Options, Cancel))!;
        using var login = await anonymous.PostAsJsonAsync(
            "/api/v1/auth/sign-in", new SignInRequest("marko@example.test", Password, new DeviceInfoDto(Guid.CreateVersion7(), "TV", "Stratos tests", "1.0")), StratosJson.Options, Cancel);
        var account = await running.Client.GetFromJsonAsync<AccountDto>($"/api/v1/accounts/{answer.AccountId}", StratosJson.Options, Cancel);
        var invite = await running.Client.GetFromJsonAsync<InviteDto>($"/api/v1/invites/{created.Invite.Id}", StratosJson.Options, Cancel);

        // Assert
        redeemed.StatusCode.Should().Be(HttpStatusCode.Created);
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        account!.IsHousehold.Should().BeTrue();
        account.HasAllLibraries.Should().BeTrue();
        account.IsServerAdmin.Should().BeFalse();
        account.MaxConcurrentStreams.Should().Be(0);
        account.AllowsRemoteSignIn.Should().BeTrue();
        account.Profiles.Should().ContainSingle().Which.Role.Should().Be(Stratos.Sdk.UserRole.AccountAdmin);
        invite!.Status.Should().Be(InviteStatus.Redeemed);
        invite.RedeemedAccountId.Should().Be(answer.AccountId);
    }

    /// <summary>
    /// Verifies that a used, a withdrawn, an expired and an unknown code all get the same 404 <c>invite.invalid</c> with the
    /// same text.
    /// </summary>
    [Fact]
    public async Task Redeem_UsedRevokedExpiredOrUnknown_GetsTheSameAnswer()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        host.Builder.Services.AddSingleton<TimeProvider>(clock);
        await using var running = await StartAsAdminAsync(host);
        var used = await CreateAsync(running, new CreateInviteRequest());
        var revoked = await CreateAsync(running, new CreateInviteRequest());
        var expiring = await CreateAsync(running, new CreateInviteRequest(ExpiresInHours: 1));
        (await running.Client.DeleteAsync($"/api/v1/invites/{revoked.Invite.Id}", Cancel)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var anonymous = Anonymous(running);
        (await anonymous.PostAsJsonAsync("/api/v1/invites/redeem", Redeem(used.Code, "first@example.test"), StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        clock.Advance(TimeSpan.FromHours(1));

        // Act
        var answers = new List<(HttpStatusCode Status, string? Code, string? Detail)>();
        foreach (var code in new[] { used.Code, revoked.Code, expiring.Code, "ABCD-EFGH-JKLM" })
        {
            using var response = await anonymous.PostAsJsonAsync("/api/v1/invites/redeem", Redeem(code, $"{Guid.CreateVersion7():N}@example.test"), StratosJson.Options, Cancel);
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
            answers.Add((response.StatusCode, problem!.Extensions!["code"].GetString(), problem.Detail));
        }

        // Assert
        answers.Should().AllBeEquivalentTo((HttpStatusCode.NotFound, "invite.invalid", answers[0].Detail));
    }

    /// <summary>Verifies that a weak password is refused and leaves the invite usable for another try.</summary>
    [Fact]
    public async Task Redeem_WeakPassword_LeavesTheInviteUsable()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsAdminAsync(host);
        var created = await CreateAsync(running, new CreateInviteRequest());
        using var anonymous = Anonymous(running);

        // Act
        using var weak = await anonymous.PostAsJsonAsync("/api/v1/invites/redeem", Redeem(created.Code, "ivo@example.test") with { Password = "short" }, StratosJson.Options, Cancel);
        using var retry = await anonymous.PostAsJsonAsync("/api/v1/invites/redeem", Redeem(created.Code, "ivo@example.test"), StratosJson.Options, Cancel);

        // Assert
        weak.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        retry.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    /// <summary>Verifies that guessing codes runs into the sign-in rate limit (429 with Retry-After).</summary>
    [Fact]
    public async Task Redeem_ManyWrongCodes_IsRateLimited()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=3", "--Stratos:Network:TrustedProxies:0=127.0.0.1");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);

        // Act
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/invites/redeem")
            {
                Content = JsonContent.Create(Redeem($"ABCD-EFGH-JKL{(char)('A' + i)}", "x@example.test"), options: StratosJson.Options),
            };
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", "192.168.1.30");
            using var response = await running.Client.SendAsync(request, Cancel);
            statuses.Add(response.StatusCode);
        }

        // Assert
        statuses.Should().Equal(HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests);
    }

    /// <summary>
    /// Verifies the admin's checks: a household invite that names libraries and an expiry out of range are refused, a used
    /// invite cannot be withdrawn, and someone without a sign-in can make no invite.
    /// </summary>
    [Fact]
    public async Task CreateAndRevoke_InvalidRequests_AreRefused()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsAdminAsync(host);
        var used = await CreateAsync(running, new CreateInviteRequest());
        using var anonymous = Anonymous(running);
        (await anonymous.PostAsJsonAsync("/api/v1/invites/redeem", Redeem(used.Code, "ana2@example.test"), StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);

        // Act
        using var household = await running.Client.PostAsJsonAsync("/api/v1/invites", new CreateInviteRequest(IsHousehold: true, LibraryIds: [Guid.CreateVersion7()]), StratosJson.Options, Cancel);
        using var expiry = await running.Client.PostAsJsonAsync("/api/v1/invites", new CreateInviteRequest(ExpiresInHours: 721), StratosJson.Options, Cancel);
        using var unknownLibrary = await running.Client.PostAsJsonAsync("/api/v1/invites", new CreateInviteRequest(LibraryIds: [Guid.CreateVersion7()]), StratosJson.Options, Cancel);
        using var revokeUsed = await running.Client.DeleteAsync($"/api/v1/invites/{used.Invite.Id}", Cancel);
        using var notSignedIn = await anonymous.PostAsJsonAsync("/api/v1/invites", new CreateInviteRequest(), StratosJson.Options, Cancel);

        // Assert
        (await CodeAsync(household)).Should().Be("invite.librariesForHousehold");
        (await CodeAsync(expiry)).Should().Be("invite.expiryInvalid");
        unknownLibrary.StatusCode.Should().Be(HttpStatusCode.NotFound);
        revokeUsed.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodeAsync(revokeUsed)).Should().Be("invite.alreadyRedeemed");
        notSignedIn.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static RedeemInviteRequest Redeem(string code, string email) => new(code, email, Password, "Marko", "hr");

    private static async Task<RunningHost> StartAsAdminAsync(TestHost host)
    {
        if (!host.Builder.Services.Any(service => service.ServiceType == typeof(TimeProvider) && service.ImplementationInstance is ManualTimeProvider))
        {
            host.Builder.Services.AddSingleton<TimeProvider>(new ManualTimeProvider(_start));
        }

        var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        return running;
    }

    private static async Task<InviteCreatedDto> CreateAsync(RunningHost running, CreateInviteRequest request)
    {
        using var response = await running.Client.PostAsJsonAsync("/api/v1/invites", request, StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<InviteCreatedDto>(StratosJson.Options, Cancel))!;
    }

    private static HttpClient Anonymous(RunningHost running) => running.NewClient();

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        return problem?.Extensions is { } extensions && extensions.TryGetValue("code", out var code) ? code.GetString() : null;
    }
}
