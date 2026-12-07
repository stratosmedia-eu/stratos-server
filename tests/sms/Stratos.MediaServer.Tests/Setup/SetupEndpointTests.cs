// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Accounts;
using Stratos.Core.Auth;
using Stratos.Core.Database;
using Stratos.MediaServer.Setup;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Setup;

/// <summary>
/// Tests the first-run setup through the real host on SQLite (DECISIONS.md D-16): who may claim a new server,
/// what the claim stores, and that it works once.
/// </summary>
public sealed class SetupEndpointTests
{
    private const string StatusUrl = "/api/v1/setup/status";
    private const string AdminUrl = "/api/v1/setup/admin";
    private const string Password = "Zelena-Jabuka-2026!";

    /// <summary>
    /// Lets the tests below reach the setup with an unknown caller (an untrusted forwarding header), which NET1-04
    /// otherwise refuses outright (<c>RemoteHardeningTests</c>): these tests are about the setup code.
    /// </summary>
    private const string AllowRemoteSetup = "--Stratos:Security:AllowRemoteSetup=true";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a new server reports that it needs the setup, without a code for a caller on its own machine, and tells its clock.</summary>
    [Fact]
    public async Task GetStatus_NewServerAndLocalCaller_NeedsSetupWithoutACode()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 10, 12, 14, 30, 0, TimeSpan.Zero);
        using var host = TestHost.Create();
        host.Builder.Services.AddSingleton<TimeProvider>(new ManualTimeProvider(now));
        await using var running = await StartMigratedAsync(host);

        // Act
        var status = await running.Client.GetFromJsonAsync<SetupStatusDto>(StatusUrl, StratosJson.Options, Cancel);

        // Assert
        status!.CodeRequired.Should().BeFalse();
        status.ServerTime.Should().Be(now);
        status.CodeExpiresAt.Should().Be(now + SetupCode.Lifetime);
        (await GetInfoAsync(running)).SetupRequired.Should().BeTrue();
    }

    /// <summary>Verifies that a server whose migrations have not run answers its public information without the setup flag, and has no setup API yet.</summary>
    [Fact]
    public async Task GetInfo_MigrationsNotFinished_HasNoSetupFlagAndNoSetupApi()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);

        // Act
        var info = await GetInfoAsync(running);
        using var status = await running.Client.GetAsync(StatusUrl, Cancel);

        // Assert
        info.SetupRequired.Should().BeNull();
        status.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that a caller that came through a proxy counts as another machine and is told to bring the code.</summary>
    [Fact]
    public async Task GetStatus_NewServerAndRemoteCaller_NeedsTheCode()
    {
        // Arrange
        using var host = TestHost.Create(AllowRemoteSetup);
        await using var running = await StartMigratedAsync(host);
        using var request = new HttpRequestMessage(HttpMethod.Get, StatusUrl);
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");

        // Act
        using var response = await running.Client.SendAsync(request, Cancel);
        var status = await response.Content.ReadFromJsonAsync<SetupStatusDto>(StratosJson.Options, Cancel);

        // Assert
        status!.CodeRequired.Should().BeTrue();
    }

    /// <summary>
    /// Verifies the whole claim from the server's own machine: 201 with the new identifiers; the account is the
    /// server admin, a household account without a stream limit, with an admin profile in the admin's language; the
    /// password is stored as an Argon2id hash that verifies; the regional settings are stored; the setup code file
    /// is gone; and afterwards the status route is gone too and the server information no longer asks for a setup.
    /// </summary>
    [Fact]
    public async Task PostAdmin_LocalCallerWithoutCode_CreatesTheServerAdminAndStoresTheSettings()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        var code = running.App.Services.GetRequiredService<SetupCode>();
        code.Announce();

        // Act
        using var response = await running.Client.PostAsJsonAsync(AdminUrl, Request(), StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<SetupAdminResponse>(StratosJson.Options, Cancel);
        response.Headers.Location!.OriginalString.Should().Be($"/api/v1/accounts/{created!.AccountId}");

        var account = await running.App.Services.GetRequiredService<IAccountRepository>().GetByEmailAsync("ana@example.test", Cancel);
        account!.Id.Should().Be(created.AccountId);
        account.IsServerAdmin.Should().BeTrue();
        account.IsHousehold.Should().BeTrue();
        account.MaxConcurrentStreams.Should().Be(Account.UnlimitedStreams);
        var profile = account.Profiles.Should().ContainSingle().Subject;
        profile.Id.Should().Be(created.ProfileId);
        profile.Name.Should().Be("Ana");
        profile.IsAccountAdmin.Should().BeTrue();
        profile.Language.Should().Be("en-GB");
        account.PasswordHash.Should().StartWith("$argon2id$").And.NotContain(Password);
        running.App.Services.GetRequiredService<IPasswordHasher>().Verify(Password, account.PasswordHash).Should().NotBe(PasswordCheck.Failed);

        (await ReadSettingsAsync(running)).Should().Contain(
        [
            new("server.timeZone", "\"Europe/Zagreb\""),
            new("server.timeFormat", "\"twentyFourHour\""),
            new("server.dateFormat", "\"dayMonthYear\""),
            new("server.language", "\"hr\""),
        ]).And.ContainKey("setup.completedAt");
        // Setup stores exactly these five; start-up jobs keep their own markers (ratings.backfill, PROF-05.3) beside them.
        (await ReadSettingsAsync(running)).Keys
            .Where(key => key.StartsWith("server.", StringComparison.Ordinal) || key.StartsWith("setup.", StringComparison.Ordinal))
            .Should().HaveCount(5);
        File.Exists(code.FilePath).Should().BeFalse();

        using var statusResponse = await running.Client.GetAsync(StatusUrl, Cancel);
        await ShouldBeGoneAsync(statusResponse);
        (await GetInfoAsync(running)).SetupRequired.Should().BeNull();
    }

    /// <summary>
    /// Verifies the acceptance rule "setup can't be called twice": once the server is set up it has no setup API. The
    /// second call gets the 404 of a route that does not exist, whoever makes it and whatever code it carries, and
    /// the server still has one account.
    /// </summary>
    [Fact]
    public async Task PostAdmin_ServerAlreadySetUp_Returns404AndCreatesNothing()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        (await running.Client.PostAsJsonAsync(AdminUrl, Request(), StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        using var remote = new HttpRequestMessage(HttpMethod.Post, AdminUrl)
        {
            Content = JsonContent.Create(Request() with { Email = "second@example.test", SetupCode = "AAAA-BBBB-CCCC" }, options: StratosJson.Options),
        };
        remote.Headers.Add("X-Forwarded-For", "203.0.113.7");

        // Act
        using var local = await running.Client.PostAsJsonAsync(AdminUrl, Request() with { Email = "second@example.test" }, StratosJson.Options, Cancel);
        using var fromRemote = await running.Client.SendAsync(remote, Cancel);

        // Assert
        await ShouldBeGoneAsync(local);
        await ShouldBeGoneAsync(fromRemote);
        (await CountAccountsAsync(running)).Should().Be(1);
    }

    /// <summary>
    /// Verifies that after the setup nothing below the setup path shows that it ever existed: a wrong method, an
    /// unreadable body, another casing, and a path below it all get the 404 of an unknown route, where routing alone
    /// would answer 405 or 400.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path.</param>
    /// <param name="body">The request body, or <c>null</c> for none.</param>
    [Theory]
    [InlineData("GET", "/api/v1/setup/admin", null)]
    [InlineData("POST", "/api/v1/setup/status", "{}")]
    [InlineData("POST", "/api/v1/setup/admin", "{}")]
    [InlineData("POST", "/api/v1/setup/admin", "not json")]
    [InlineData("DELETE", "/api/v1/setup/admin", null)]
    [InlineData("GET", "/API/V1/SETUP/STATUS", null)]
    [InlineData("GET", "/api/v1/setup", null)]
    [InlineData("GET", "/api/v1/setup/status/more", null)]
    public async Task AnySetupRequest_ServerAlreadySetUp_Returns404(string method, string path, string? body)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        (await running.Client.PostAsJsonAsync(AdminUrl, Request(), StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        // Act
        using var response = await running.Client.SendAsync(request, Cancel);

        // Assert
        await ShouldBeGoneAsync(response);
    }

    /// <summary>Verifies that a caller from another machine gets nowhere without the code or with a wrong one, and that nothing is created.</summary>
    /// <param name="setupCode">No code, an empty one, and a well-formed wrong one.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AAAA-BBBB-CCCC")]
    public async Task PostAdmin_RemoteCallerWithoutTheCode_Returns403AndCreatesNothing(string? setupCode)
    {
        // Arrange
        using var host = TestHost.Create(AllowRemoteSetup);
        await using var running = await StartMigratedAsync(host);
        running.App.Services.GetRequiredService<SetupCode>().Announce();

        // Act
        using var response = await PostFromRemoteAsync(running, Request() with { SetupCode = setupCode });

        // Assert
        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, "setup.codeInvalid");
        (await CountAccountsAsync(running)).Should().Be(0);
    }

    /// <summary>Verifies that a caller from another machine claims the server with the code from the file, typed in lower case without dashes.</summary>
    [Fact]
    public async Task PostAdmin_RemoteCallerWithTheCodeFromTheFile_CreatesTheAdmin()
    {
        // Arrange
        using var host = TestHost.Create(AllowRemoteSetup);
        await using var running = await StartMigratedAsync(host);
        var code = running.App.Services.GetRequiredService<SetupCode>();
        code.Announce();
        var typed = File.ReadLines(code.FilePath).First().Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();

        // Act
        using var response = await PostFromRemoteAsync(running, Request() with { SetupCode = typed });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await CountAccountsAsync(running)).Should().Be(1);
        File.Exists(code.FilePath).Should().BeFalse();
    }

    /// <summary>
    /// Verifies the 30 minutes: after them a caller from another machine is told that the code has expired, even
    /// with the right code, while a caller on the server's own machine can still finish the setup.
    /// </summary>
    [Fact]
    public async Task PostAdmin_CodeExpired_RefusesRemoteCallersAndStillServesLocalOnes()
    {
        // Arrange
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 10, 12, 18, 0, 0, TimeSpan.Zero));
        using var host = TestHost.Create(AllowRemoteSetup);
        host.Builder.Services.AddSingleton<TimeProvider>(clock);
        await using var running = await StartMigratedAsync(host);
        var code = running.App.Services.GetRequiredService<SetupCode>();
        code.Announce();
        var right = File.ReadLines(code.FilePath).First();
        clock.Advance(SetupCode.Lifetime);

        // Act
        using var remote = await PostFromRemoteAsync(running, Request() with { SetupCode = right });
        var accountsAfterRemote = await CountAccountsAsync(running);
        using var local = await running.Client.PostAsJsonAsync(AdminUrl, Request(), StratosJson.Options, Cancel);

        // Assert
        await ShouldBeProblemAsync(remote, HttpStatusCode.Forbidden, "setup.codeExpired");
        accountsAfterRemote.Should().Be(0);
        local.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    /// <summary>Verifies that a refused answer is a 400 with the domain's code, and that the server stays unclaimed with its code.</summary>
    /// <param name="field">Which answer is wrong.</param>
    /// <param name="value">The wrong answer.</param>
    /// <param name="expectedCode">The code of the problem.</param>
    [Theory]
    [InlineData("password", "kratka", "password.tooShort")]
    [InlineData("password", "sve-mala-slova-bez-broja", "password.missingCharacterKind")]
    [InlineData("email", "ana", "account.emailInvalid")]
    [InlineData("timeZone", "Mars/Olympus", "regionalSettings.timeZoneInvalid")]
    public async Task PostAdmin_AnswerRefused_Returns400AndTheServerStaysUnclaimed(string field, string value, string expectedCode)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        var code = running.App.Services.GetRequiredService<SetupCode>();
        code.Announce();
        var request = field switch
        {
            "password" => Request() with { Password = value },
            "email" => Request() with { Email = value },
            _ => Request() with { TimeZone = value },
        };

        // Act
        using var response = await running.Client.PostAsJsonAsync(AdminUrl, request, StratosJson.Options, Cancel);

        // Assert
        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, expectedCode);
        (await CountAccountsAsync(running)).Should().Be(0);
        File.Exists(code.FilePath).Should().BeTrue();
    }

    /// <summary>Verifies that an enum value the contract does not know is refused at the boundary.</summary>
    [Fact]
    public async Task PostAdmin_UnknownTimeFormat_Returns400()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        using var content = new StringContent(
            """{ "email": "ana@example.test", "password": "Zelena-Jabuka-2026!", "profileName": "Ana", "timeZone": "UTC", "timeFormat": "decimal", "dateFormat": "dayMonthYear", "serverLanguage": "hr", "adminLanguage": "hr" }""",
            System.Text.Encoding.UTF8,
            "application/json");

        // Act
        using var response = await running.Client.PostAsync(AdminUrl, content, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CountAccountsAsync(running)).Should().Be(0);
    }

    /// <summary>Verifies that of several claims at the same moment exactly one succeeds and the server ends with one account.</summary>
    [Fact]
    public async Task PostAdmin_SeveralCallersAtOnce_ExactlyOneSucceeds()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(caller =>
            running.Client.PostAsJsonAsync(AdminUrl, Request() with { Email = $"caller{caller}@example.test" }, StratosJson.Options, Cancel)));

        // Assert
        responses.Count(response => response.StatusCode == HttpStatusCode.Created).Should().Be(1);
        responses.Count(response => response.StatusCode == HttpStatusCode.NotFound).Should().Be(3);
        (await CountAccountsAsync(running)).Should().Be(1);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    /// <summary>
    /// Verifies that neither the password nor the setup code a caller sent reaches a log entry or a response, at any
    /// log level, on success and on refusal.
    /// </summary>
    [Fact]
    public async Task PostAdmin_SuccessAndRefusal_NeverLogOrReturnTheSecrets()
    {
        // Arrange
        const string wrongCode = "ZZZZ-YYYY-XXXX";
        using var host = TestHost.Create(AllowRemoteSetup);
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs).SetMinimumLevel(LogLevel.Trace);
        await using var running = await StartMigratedAsync(host);

        // Act
        using var refused = await PostFromRemoteAsync(running, Request() with { SetupCode = wrongCode });
        using var accepted = await running.Client.PostAsJsonAsync(AdminUrl, Request(), StratosJson.Options, Cancel);

        // Assert
        accepted.StatusCode.Should().Be(HttpStatusCode.Created);
        var bodies = await refused.Content.ReadAsStringAsync(Cancel) + await accepted.Content.ReadAsStringAsync(Cancel);
        bodies.Should().NotContainAny(Password, wrongCode);
        logs.Entries.Should().NotBeEmpty();
        logs.Entries.Select(entry => entry.Message + entry.Exception).Should().AllSatisfy(text => text.Should().NotContainAny(Password, wrongCode));
    }

    /// <summary>
    /// Verifies the start-up step: a server without an account announces its code, and one that has an account
    /// removes a code file that was left behind.
    /// </summary>
    [Fact]
    public async Task AnnounceSetupAsync_BeforeAndAfterTheSetup_AnnouncesThenRemovesTheCode()
    {
        // Arrange
        using var host = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs);
        await using var running = await StartMigratedAsync(host);
        var code = running.App.Services.GetRequiredService<SetupCode>();

        // Act
        await StratosHost.AnnounceSetupAsync(running.App, Cancel);
        var announced = File.ReadLines(code.FilePath).First();
        (await running.Client.PostAsJsonAsync(AdminUrl, Request(), StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        await File.WriteAllTextAsync(code.FilePath, announced, Cancel);
        await StratosHost.AnnounceSetupAsync(running.App, Cancel);

        // Assert
        logs.Entries.Where(entry => entry.Category == typeof(SetupCode).FullName).Should().ContainSingle()
            .Which.Message.Should().Contain(announced);
        File.Exists(code.FilePath).Should().BeFalse();
    }

    private static SetupAdminRequest Request() =>
        new("ana@example.test", Password, "Ana", "Europe/Zagreb", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr", "en-GB");

    private static async Task<RunningHost> StartMigratedAsync(TestHost host)
    {
        var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        return running;
    }

    private static async Task<HttpResponseMessage> PostFromRemoteAsync(RunningHost running, SetupAdminRequest body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, AdminUrl) { Content = JsonContent.Create(body, options: StratosJson.Options) };
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");
        return await running.Client.SendAsync(request, Cancel);
    }

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        problem!.Extensions!["code"].GetString().Should().Be(code);
    }

    private static async Task ShouldBeGoneAsync(HttpResponseMessage response)
    {
        // Exactly what an unknown route answers: nothing in it says that a setup ever existed.
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await response.Content.ReadAsStringAsync(Cancel);
        body.Should().Be("Not Found").And.NotContainEquivalentOf("setup");
    }

    private static async Task<ServerInfoDto> GetInfoAsync(RunningHost running) =>
        (await running.Client.GetFromJsonAsync<ServerInfoDto>("/api/v1/system/info", StratosJson.Options, Cancel))!;

    private static async Task<int> CountAccountsAsync(RunningHost running)
    {
        await using var connection = await running.App.Services.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync(Cancel);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM accounts", cancellationToken: Cancel));
    }

    private static async Task<Dictionary<string, string>> ReadSettingsAsync(RunningHost running)
    {
        await using var connection = await running.App.Services.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync(Cancel);
        var rows = await connection.QueryAsync<(string Key, string Value)>(new CommandDefinition("SELECT key, value FROM server_settings", cancellationToken: Cancel));
        return rows.ToDictionary(row => row.Key, row => row.Value);
    }
}
