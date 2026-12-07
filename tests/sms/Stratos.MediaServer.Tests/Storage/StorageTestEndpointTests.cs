// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Stratos.MediaServer.Http;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;
using Stratos.MediaServer.Tests.Auth;

namespace Stratos.MediaServer.Tests.Storage;

/// <summary>Tests for <c>POST /api/v1/system/storage/test</c>.</summary>
public sealed class StorageTestEndpointTests
{
    private const string Url = "/api/v1/system/storage/test";
    private const string UserName = "media-reader-7Qx";
    private const string Password = "correct horse battery staple 9Zk";
    private const string Domain = "HOMELAN-4Tb";

    /// <summary>Verifies that a folder the server can read is reported as reachable, with the number of its entries.</summary>
    [Fact]
    public async Task Post_LocalFolderThatExists_ReturnsReachable()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: cancellationToken);
        await running.SignInAsAdminAsync(cancellationToken);
        var folder = Directory.CreateDirectory(Path.Combine(host.DataDir, "media")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "film.mkv"), "content", cancellationToken);
        Directory.CreateDirectory(Path.Combine(folder, "Series"));

        // Act
        var response = await running.Client.PostAsJsonAsync(Url, new StorageTestRequest(StorageKind.Local, folder), StratosJson.Options, cancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<StorageTestResponse>(StratosJson.Options, cancellationToken);
        body.Should().Be(new StorageTestResponse(Reachable: true, HasCredentials: false, EntryCount: 2));
    }

    /// <summary>Verifies that a folder that is not there is an answer (offline), not an HTTP error: the request itself was fine.</summary>
    [Fact]
    public async Task Post_LocalFolderThatIsMissing_ReturnsNotReachableWithOffline()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: cancellationToken);
        await running.SignInAsAdminAsync(cancellationToken);
        var request = new StorageTestRequest(StorageKind.Local, Path.Combine(host.DataDir, "not-mounted"));

        // Act
        var response = await running.Client.PostAsJsonAsync(Url, request, StratosJson.Options, cancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<StorageTestResponse>(StratosJson.Options, cancellationToken);
        body!.Reachable.Should().BeFalse();
        body.ErrorCode.Should().Be("storage.offline");
        body.Message.Should().NotBeNullOrWhiteSpace();
        body.EntryCount.Should().BeNull();
    }

    /// <summary>
    /// Verifies the acceptance rule of NSRC-03: with credentials in the request, the response carries the
    /// "has credentials" flag and nothing of the credentials, and no log entry at any level holds them.
    /// </summary>
    [Fact]
    public async Task Post_ShareWithCredentials_ReturnsOnlyTheFlagAndLogsNoSecret()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs).SetMinimumLevel(LogLevel.Trace);
        await using var running = await host.StartAsync(cancellationToken: cancellationToken);
        await running.SignInAsAdminAsync(cancellationToken);
        var request = new StorageTestRequest(StorageKind.Smb, $"smb://127.0.0.1:{GetClosedPort()}/media", UserName, Password, Domain);

        // Act
        var response = await running.Client.PostAsJsonAsync(Url, request, StratosJson.Options, cancellationToken);

        // Assert
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        json.Should().Contain("\"hasCredentials\":true").And.Contain("\"reachable\":false").And.Contain("storage.offline");
        json.Should().NotContainAny(UserName, Password, Domain);
        logs.Entries.Should().NotBeEmpty("the request itself is logged");
        logs.Entries.Select(entry => entry.Message + entry.Exception).Should().AllSatisfy(
            text => text.Should().NotContainAny(UserName, Password, Domain));
    }

    /// <summary>Verifies that a share tested without credentials reports guest access.</summary>
    [Fact]
    public async Task Post_ShareWithoutCredentials_ReportsNoCredentials()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: cancellationToken);
        await running.SignInAsAdminAsync(cancellationToken);
        var request = new StorageTestRequest(StorageKind.Smb, $"smb://127.0.0.1:{GetClosedPort()}/media");

        // Act
        var response = await running.Client.PostAsJsonAsync(Url, request, StratosJson.Options, cancellationToken);

        // Assert
        var body = await response.Content.ReadFromJsonAsync<StorageTestResponse>(StratosJson.Options, cancellationToken);
        body!.HasCredentials.Should().BeFalse();
        body.Reachable.Should().BeFalse();
    }

    /// <summary>Verifies that a request that is not well-formed is a 400 problem, and that a password inside the address is not echoed.</summary>
    /// <param name="kind">The kind as it is sent.</param>
    /// <param name="location">A relative path, an address without a share, and an address with a password inside.</param>
    /// <param name="expectedDetail">A part of the problem's detail.</param>
    [Theory]
    [InlineData("local", "media/movies", "absolute path")]
    [InlineData("smb", "smb://nas", "smb://host/share/path")]
    [InlineData("smb", "smb://reader:hunter2@nas/media", "must not contain a user name or password")]
    public async Task Post_LocationNotWellFormed_Returns400(string kind, string location, string expectedDetail)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: cancellationToken);
        await running.SignInAsAdminAsync(cancellationToken);

        // Act
        var response = await running.Client.PostAsJsonAsync(Url, new { kind, location }, cancellationToken);

        // Assert
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be(ProblemDetailsDto.ContentType);
        json.Should().Contain(expectedDetail).And.NotContain("hunter2");
    }

    /// <summary>Verifies that a password without a user name is a 400 problem.</summary>
    [Fact]
    public async Task Post_PasswordWithoutUserName_Returns400()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: cancellationToken);
        await running.SignInAsAdminAsync(cancellationToken);

        // Act
        var response = await running.Client.PostAsJsonAsync(
            Url, new StorageTestRequest(StorageKind.Smb, "smb://nas/media", Password: Password), StratosJson.Options, cancellationToken);

        // Assert
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        json.Should().NotContain(Password);
    }

    /// <summary>
    /// Verifies the server-admin policy that replaced the "callers on this machine only" stand-in (AUTH-05, GAPS #4):
    /// without a sign-in the answer is 401, a signed-in account that is not the server admin gets 403 as Problem Details,
    /// and the server admin from outside the home network gets 404 (the route is on the administration port, D-37).
    /// </summary>
    [Fact]
    public async Task Post_NotSignedInOrNotServerAdmin_IsRefusedAndTheAdminFromOutsideIsNotFound()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: cancellationToken);
        await running.SignInAsAdminAsync(cancellationToken);
        var body = new StorageTestRequest(StorageKind.Local, host.DataDir);
        (await running.Client.PostAsJsonAsync(
            "/api/v1/accounts", new Stratos.Sdk.Auth.CreateAccountRequest("guest@example.test", "Plava-Kruska-2027?", "Gost"), StratosJson.Options, cancellationToken)).StatusCode.Should().Be(HttpStatusCode.Created);
        using var anonymousClient = running.NewClient();
        var guestLogin = await anonymousClient.PostAsJsonAsync(
            "/api/v1/auth/sign-in",
            new Stratos.Sdk.Auth.SignInRequest("guest@example.test", "Plava-Kruska-2027?", new Stratos.Sdk.Auth.DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0")),
            StratosJson.Options,
            cancellationToken);
        var guest = (await guestLogin.Content.ReadFromJsonAsync<Stratos.Sdk.Auth.TokenResponse>(StratosJson.Options, cancellationToken))!;

        // Act
        var anonymous = await anonymousClient.PostAsJsonAsync(Url, body, StratosJson.Options, cancellationToken);
        using var asGuest = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(body, options: StratosJson.Options) };
        asGuest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", guest.AccessToken);
        var guestResponse = await anonymousClient.SendAsync(asGuest, cancellationToken);
        using var throughProxy = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(body, options: StratosJson.Options) };
        throughProxy.Headers.Add("X-Forwarded-For", "203.0.113.9");
        var adminResponse = await running.Client.SendAsync(throughProxy, cancellationToken);

        // Assert
        guest.Role.Should().Be(Stratos.Sdk.UserRole.AccountAdmin);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        guestResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        guestResponse.Content.Headers.ContentType!.MediaType.Should().Be(ProblemDetailsDto.ContentType);
        adminResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies which callers count as "on this machine".</summary>
    /// <param name="remoteAddress">The address of the caller, or <c>null</c> for a connection without one.</param>
    /// <param name="forwardedFor">The value of a forwarding header, or <c>null</c> for none.</param>
    /// <param name="expected">Whether the caller is local.</param>
    [Theory]
    [InlineData("127.0.0.1", null, true)]
    [InlineData("::1", null, true)]
    [InlineData("::ffff:127.0.0.1", null, true)]
    [InlineData(null, null, true)]
    [InlineData("192.0.2.10", null, false)]
    [InlineData("::ffff:192.0.2.10", null, false)]
    [InlineData("2001:db8::1", null, false)]
    [InlineData("127.0.0.1", "203.0.113.9", false)]
    public void IsLocal_CallerAddress_TellsLocalFromRemote(string? remoteAddress, string? forwardedFor, bool expected)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = remoteAddress is null ? null : IPAddress.Parse(remoteAddress);
        if (forwardedFor is not null)
        {
            context.Request.Headers["Forwarded"] = $"for={forwardedFor}";
        }

        // Act
        var isLocal = LocalCallerFilter.IsLocal(context);

        // Assert
        isLocal.Should().Be(expected);
    }

    private static int GetClosedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
