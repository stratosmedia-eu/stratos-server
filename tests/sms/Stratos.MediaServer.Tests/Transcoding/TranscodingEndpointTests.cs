// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Results;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Server;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Transcoding;

/// <summary>Verifies the administrator-only transcoding capability endpoints without accessing hardware.</summary>
public sealed class TranscodingEndpointTests
{
    /// <summary>Verifies the matrix is admin-only and the manual probe request is accepted for background execution.</summary>
    [Fact]
    public async Task TranscodingEndpoints_AdminGetsMatrixAndCanQueueProbe()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Services.RemoveAll<IFfmpegRunner>();
        host.Builder.Services.AddSingleton<IFfmpegRunner>(new FakeFfmpegRunner());
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        using var unauthorized = await running.Client.GetAsync("/api/v1/system/transcoding", TestContext.Current.CancellationToken);
        unauthorized.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var tokens = await running.SignInAsAdminAsync(TestContext.Current.CancellationToken);
        running.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        // Act
        using var response = await running.Client.GetAsync("/api/v1/system/transcoding", TestContext.Current.CancellationToken);
        var matrix = await response.Content.ReadFromJsonAsync<TranscodingCapabilitiesDto>(StratosJson.Options, TestContext.Current.CancellationToken);
        using var queued = await running.Client.PostAsync("/api/v1/system/transcoding/probe", content: null, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        matrix!.Backends.Select(backend => backend.Name).Should().Contain("software");
        queued.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    private sealed class FakeFfmpegRunner : IFfmpegRunner
    {
        public Task<Result<FfmpegOutput>> RunAsync(FfmpegCommand command, FfmpegRunOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<FfmpegOutput>>(new FfmpegOutput(string.Empty, false, string.Empty));
    }
}
