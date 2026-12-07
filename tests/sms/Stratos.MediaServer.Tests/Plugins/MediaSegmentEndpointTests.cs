// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Intro;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Checks native and Jellyfin-compatible playback segments using the stored season detection data.</summary>
public sealed class MediaSegmentEndpointTests
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2026!";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that both APIs use the stored intro, agree on its interval and omit a low-confidence result.</summary>
    [Fact]
    public async Task MediaSegments_DetectedIntro_ReturnsMillisecondsAndJellyfinTicks()
    {
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var detected = host.EpisodeS1E1.Id;
        var hidden = host.EpisodeS1E2.Id;
        await SeedSegmentsAsync(host, new(detected, 1_234, 44_567, 0.94, true), new(hidden, 2_500, 35_000, 0.49, false));
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        var native = await host.Running.Client.GetFromJsonAsync<JsonElement>($"/api/v1/items/{detected}/segments", Cancel);
        var compat = await host.GetJsonAsync($"/MediaSegments/{detected:N}?includeSegmentTypes=Intro", token);
        var again = await host.GetJsonAsync($"/MediaSegments/{detected:N}", token);
        var excluded = await host.GetJsonAsync($"/MediaSegments/{detected:N}?includeSegmentTypes=Outro&includeSegmentTypes=Recap", token);
        var lowConfidence = await host.Running.Client.GetFromJsonAsync<JsonElement>($"/api/v1/items/{hidden}/segments", Cancel);
        var compatLowConfidence = await host.GetJsonAsync($"/MediaSegments/{hidden:N}", token);

        native.GetArrayLength().Should().Be(1);
        native[0].GetProperty("kind").GetString().Should().Be("intro");
        native[0].GetProperty("startMs").GetInt64().Should().Be(1_234);
        native[0].GetProperty("endMs").GetInt64().Should().Be(44_567);
        compat.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);
        compat.GetProperty("StartIndex").GetInt32().Should().Be(0);
        var segment = compat.GetProperty("Items")[0];
        segment.GetProperty("ItemId").GetString().Should().Be(detected.ToString("N"));
        segment.GetProperty("Type").GetString().Should().Be("Intro");
        segment.GetProperty("StartTicks").GetInt64().Should().Be(12_340_000);
        segment.GetProperty("EndTicks").GetInt64().Should().Be(445_670_000);
        segment.GetProperty("Id").GetString().Should().Be(again.GetProperty("Items")[0].GetProperty("Id").GetString());
        excluded.GetProperty("Items").GetArrayLength().Should().Be(0);
        lowConfidence.GetArrayLength().Should().Be(0);
        compatLowConfidence.GetProperty("Items").GetArrayLength().Should().Be(0);
    }

    /// <summary>Verifies empty responses for visible items without detection data and 404 for a cached but hidden episode.</summary>
    [Fact]
    public async Task MediaSegments_MissingCacheAndHiddenEpisode_ReturnEmptyOrNotFound()
    {
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var visible = host.EpisodeS1E1.Id;
        var admin = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var nativeEmpty = await host.Running.Client.GetFromJsonAsync<JsonElement>($"/api/v1/items/{visible}/segments", Cancel);
        var compatEmpty = await host.GetJsonAsync($"/MediaSegments/{visible:N}", admin);
        nativeEmpty.GetArrayLength().Should().Be(0);
        compatEmpty.GetProperty("Items").GetArrayLength().Should().Be(0);

        await SeedSegmentsAsync(host, new IntroDetectionResult(visible, 0, 60_000, 0.95, true));
        await host.CreateGuestAsync();
        await host.GrantAsync(host.Films);
        var compatToken = await host.TokenAsync(GuestEmail, GuestPassword);
        var signIn = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Test", "Stratos tests", "1.0"));
        using var signedIn = await host.Running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", signIn, StratosJson.Options, Cancel);
        signedIn.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        tokens.Should().NotBeNull();

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/items/{visible}/segments");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens?.AccessToken);
        using var nativeHidden = await host.Running.Client.SendAsync(request, Cancel);
        using var compatHidden = await host.GetAsync($"/MediaSegments/{visible:N}", compatToken);
        nativeHidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        compatHidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task SeedSegmentsAsync(CompatBrowseTests.CompatHost host, params IntroDetectionResult[] results)
    {
        var cache = host.Running.App.Services.GetRequiredService<IOptions<StratosOptions>>().Value.CacheDir;
        var directory = IntroDetectionCache.DirectoryOf(cache);
        Directory.CreateDirectory(directory);
        await using var file = File.Create(Path.Combine(directory, $"{host.Season1.Id:N}.json"));
        await JsonSerializer.SerializeAsync(file, results.ToList(), IntroDetectionJsonContext.Default.ListIntroDetectionResult, Cancel);
    }
}
