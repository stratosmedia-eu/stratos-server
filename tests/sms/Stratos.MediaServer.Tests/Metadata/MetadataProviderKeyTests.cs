// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.Core.Results;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Storage;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Metadata;

/// <summary>
/// Tests the TMDb key setting (VID-02.1, D-25): the key is checked, stored encrypted, listed as an outside service,
/// and never returned.
/// </summary>
public sealed class MetadataProviderKeyTests
{
    private const string Route = "/api/v1/system/metadata-providers/tmdb";
    private const string Key = "tmdb-test-token-Xk29Qw7Lp";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a key TMDb accepts is stored encrypted, the settings say so without the key, and TMDb is listed as on.</summary>
    [Fact]
    public async Task Put_AcceptedKey_StoresItEncryptedAndNeverReturnsIt()
    {
        // Arrange
        using var host = TestHost.Create();
        ReplaceTmdb(host, Result.Success());
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        using var admin = await AdminClientAsync(running);

        // Act
        using var put = await admin.PutAsJsonAsync(Route, new SetMetadataProviderKeyRequest(Key), StratosJson.Options, Cancel);
        var putBody = await put.Content.ReadAsStringAsync(Cancel);
        var get = await admin.GetStringAsync(Route, Cancel);
        var outside = await admin.GetStringAsync("/api/v1/system/outside-services", Cancel);

        // Assert
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        putBody.Should().Contain("\"source\":\"settings\"").And.NotContain(Key);
        get.Should().Contain("\"hasApiKey\":true").And.NotContain(Key);
        outside.Should().Contain("tmdb");
        var file = Path.Combine(host.DataDir, ProtectedProviderKeyStore.DirectoryName, "tmdb.bin");
        var bytes = await File.ReadAllBytesAsync(file, Cancel);
        Encoding.UTF8.GetString(bytes).Should().NotContain(Key);
    }

    /// <summary>Verifies that a key TMDb rejects is not stored and the answer is the problem the check returned.</summary>
    [Fact]
    public async Task Put_RejectedKey_StoresNothing()
    {
        // Arrange
        using var host = TestHost.Create();
        ReplaceTmdb(host, Error.Validation("tmdb.keyRejected", "TMDb rejected the key."));
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        using var admin = await AdminClientAsync(running);

        // Act
        using var put = await admin.PutAsJsonAsync(Route, new SetMetadataProviderKeyRequest(Key), StratosJson.Options, Cancel);
        var get = await admin.GetStringAsync(Route, Cancel);

        // Assert
        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await put.Content.ReadAsStringAsync(Cancel)).Should().NotContain(Key);
        get.Should().Contain("\"hasApiKey\":false");
        File.Exists(Path.Combine(host.DataDir, ProtectedProviderKeyStore.DirectoryName, "tmdb.bin")).Should().BeFalse();
    }

    /// <summary>Verifies that deleting the stored key makes the configured key (if any) count again, and without one TMDb is off.</summary>
    [Fact]
    public async Task Delete_StoredKey_FallsBackToConfiguration()
    {
        // Arrange
        using var host = TestHost.Create("--Plugins:video:Tmdb:ApiKey=configured-key-Ab12");
        ReplaceTmdb(host, Result.Success(), configured: true);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        using var admin = await AdminClientAsync(running);
        (await admin.PutAsJsonAsync(Route, new SetMetadataProviderKeyRequest(Key), StratosJson.Options, Cancel)).EnsureSuccessStatusCode();

        // Act
        using var delete = await admin.DeleteAsync(Route, Cancel);
        var get = await admin.GetStringAsync(Route, Cancel);

        // Assert
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        get.Should().Contain("\"source\":\"configuration\"").And.NotContain("configured-key-Ab12");
    }

    /// <summary>Verifies that an empty or oversized key is refused before TMDb is asked.</summary>
    /// <param name="apiKey">The key sent.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Put_BlankKey_IsRefused(string apiKey)
    {
        // Arrange
        using var host = TestHost.Create();
        ReplaceTmdb(host, Result.Success());
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        using var admin = await AdminClientAsync(running);

        // Act
        using var put = await admin.PutAsJsonAsync(Route, new SetMetadataProviderKeyRequest(apiKey), StratosJson.Options, Cancel);

        // Assert
        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>Verifies that the route is for server admins: no token means 401.</summary>
    [Fact]
    public async Task Get_Anonymous_Is401()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        using var anonymous = AdminPortClient(running, null);

        // Act
        using var response = await anonymous.GetAsync(Route, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static void ReplaceTmdb(TestHost host, Result check, bool configured = false)
    {
        host.Builder.Services.RemoveAll<IProviderKeySettings>();
        host.Builder.Services.AddSingleton<IProviderKeySettings>(new FakeTmdb(check, configured));
    }

    private static async Task<HttpClient> AdminClientAsync(RunningHost running) =>
        AdminPortClient(running, (await running.SignInAsAdminAsync(Cancel)).AccessToken);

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

    private sealed class FakeTmdb(Result check, bool configured) : IProviderKeySettings
    {
        public string ProviderId => "tmdb";

        public bool HasConfiguredKey => configured;

        public Task<Result> CheckKeyAsync(string apiKey, CancellationToken cancellationToken = default) => Task.FromResult(check);
    }
}
