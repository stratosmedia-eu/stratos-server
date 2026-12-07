// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Auth;

/// <summary>Signs a test host's server admin in, for tests of routes behind the policies (AUTH-05).</summary>
internal static class AdminSignIn
{
    /// <summary>The server admin's e-mail address.</summary>
    public const string Email = "admin@example.test";

    /// <summary>The server admin's password.</summary>
    public const string Password = "Zelena-Jabuka-2026!";

    /// <summary>
    /// Migrates the database, claims the server through the first-run setup, signs the admin in, and sets the access
    /// token on <see cref="RunningHost.Client"/> for every later request.
    /// </summary>
    /// <param name="running">The started host.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The tokens of the sign-in.</returns>
    public static async Task<TokenResponse> SignInAsAdminAsync(this RunningHost running, CancellationToken cancellationToken)
    {
        await StratosHost.MigrateAsync(running.App, cancellationToken);
        var setup = new SetupAdminRequest(Email, Password, "Admin", "UTC", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "en", "en");
        using (var claimed = await running.Client.PostAsJsonAsync("/api/v1/setup/admin", setup, StratosJson.Options, cancellationToken))
        {
            claimed.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var login = new SignInRequest(Email, Password, new DeviceInfoDto(Guid.CreateVersion7(), "Test", "Stratos tests", "1.0"));
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, cancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, cancellationToken))!;
        running.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return tokens;
    }

    /// <summary>
    /// Sets a server-admin access token, made by the host's own issuer, on <see cref="RunningHost.Client"/>, without a
    /// database: for routes that only need the policy, in hosts that cannot migrate (several fake plugins share one test
    /// migration).
    /// </summary>
    /// <param name="running">The started host.</param>
    public static void AuthorizeAsServerAdmin(this RunningHost running)
    {
        var issuer = running.App.Services.GetRequiredService<IAccessTokenIssuer>();
        var token = issuer.Issue(new AccessTokenRequest(Guid.CreateVersion7(), Guid.CreateVersion7(), UserRole.ServerAdmin, Guid.CreateVersion7()));
        running.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
    }
}
