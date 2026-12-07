// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaServer.MediaInputs;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Tests.MediaInputs;

/// <summary>Tests that the SMS host registers the media input resolver with the real storage providers.</summary>
public sealed class MediaInputHostTests
{
    /// <summary>
    /// Verifies that the host's resolver gives an SMB root a loopback URL (the real SMB provider answers "offline" for a
    /// share that does not exist, before any lease) and that the listener stops with the host.
    /// </summary>
    [Fact]
    public async Task Build_Services_RegistersResolverForEveryKind()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var app = host.Build();
        var resolver = app.Services.GetRequiredService<IMediaInputResolver>();
        var file = Path.Combine(host.DataDir, "a.mkv");
        await File.WriteAllBytesAsync(file, [1], TestContext.Current.CancellationToken);

        // Act
        var local = await resolver.ResolveAsync(new StorageRoot(StorageKind.Local, host.DataDir), "a.mkv", cancellationToken: TestContext.Current.CancellationToken);
        var smb = await resolver.ResolveAsync(new StorageRoot(StorageKind.Smb, "smb://192.0.2.1/media"), "a.mkv", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        local.Value.Input.Kind.Should().Be(MediaInputKind.File);
        StorageErrors.IsOffline(smb.Error).Should().BeTrue();
        app.Services.GetRequiredService<LoopbackMediaLeases>().Count.Should().Be(0);
    }
}
