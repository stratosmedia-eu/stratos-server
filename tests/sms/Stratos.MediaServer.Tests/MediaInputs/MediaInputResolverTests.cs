// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Inputs;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Tests.MediaInputs;

/// <summary>Tests for the media input resolver: which kind of input each root gives, and the storage errors.</summary>
public sealed class MediaInputResolverTests : IAsyncLifetime
{
    private readonly MediaInputWorld _world = new();
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("stratos-nsrc04-");

    /// <inheritdoc/>
    public ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(_directory.FullName, "Movies"));
        File.WriteAllBytes(Path.Combine(_directory.FullName, "Movies", "Alpha.mkv"), [1, 2, 3]);
        _world.Remote.Add("Movies/Alpha.mkv", [1, 2, 3]);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _world.DisposeAsync();
        _directory.Delete(recursive: true);
    }

    /// <summary>Verifies that a file of a local root is given to FFmpeg as the file itself.</summary>
    [Fact]
    public async Task ResolveAsync_LocalRoot_ReturnsFile()
    {
        // Arrange
        var root = new StorageRoot(StorageKind.Local, _directory.FullName);

        // Act
        var result = await _world.Resolver.ResolveAsync(root, "Movies/Alpha.mkv", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        using var lease = result.Value;
        lease.Input.Kind.Should().Be(MediaInputKind.File);
        lease.Input.Location.Should().Be(Path.Combine(_directory.FullName, "Movies", "Alpha.mkv"));
        _world.Leases.Count.Should().Be(0);
    }

    /// <summary>
    /// Verifies that a file of a local root that is a link to a file outside the root (SEC-R5, H1) is never given to FFmpeg,
    /// and that a link inside the root is given as the path it finally leads to.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_LocalLinks_OnlyInsideTheRoot()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs a privilege the test account may not have.");
        var outside = Directory.CreateTempSubdirectory("stratos-nsrc04-outside-");
        try
        {
            File.WriteAllText(Path.Combine(outside.FullName, "secret.mkv"), "not for FFmpeg");
            File.CreateSymbolicLink(Path.Combine(_directory.FullName, "Movies", "Escape.mkv"), Path.Combine(outside.FullName, "secret.mkv"));
            File.CreateSymbolicLink(Path.Combine(_directory.FullName, "Movies", "Inside.mkv"), "Alpha.mkv");
            var root = new StorageRoot(StorageKind.Local, _directory.FullName);

            // Act
            var escape = await _world.Resolver.ResolveAsync(root, "Movies/Escape.mkv", cancellationToken: TestContext.Current.CancellationToken);
            var inside = await _world.Resolver.ResolveAsync(root, "Movies/Inside.mkv", cancellationToken: TestContext.Current.CancellationToken);

            // Assert
            escape.Error.Code.Should().Be("storage.notFound");
            using var lease = inside.Value;
            lease.Input.Location.Should().Be(Path.Combine(_directory.FullName, "Movies", "Alpha.mkv"));
        }
        finally
        {
            outside.Delete(recursive: true);
        }
    }

    /// <summary>Verifies that a file of a non-local root is given to FFmpeg as a loopback URL with a token, revoked on dispose.</summary>
    [Fact]
    public async Task ResolveAsync_RemoteRoot_ReturnsLoopbackUrlUntilDisposed()
    {
        // Act
        var result = await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, "Movies/Alpha.mkv", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var lease = result.Value;
        lease.Input.Kind.Should().Be(MediaInputKind.LoopbackHttp);
        var url = new Uri(lease.Input.Location);
        url.Host.Should().Be("127.0.0.1");
        url.AbsolutePath.Should().EndWith("/Alpha.mkv");
        url.Query.Should().StartWith("?token=");
        _world.Leases.Count.Should().Be(1);

        lease.Dispose();
        lease.Dispose();
        _world.Leases.Count.Should().Be(0);
    }

    /// <summary>Verifies that the provider's answer comes back as the error, for every kind of root.</summary>
    /// <param name="local">Whether the root is local.</param>
    /// <param name="path">The path.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData(true, "Movies/Missing.mkv", "storage.notFound")]
    [InlineData(false, "Movies/Missing.mkv", "storage.notFound")]
    [InlineData(true, "Movies", "storage.notAFile")]
    [InlineData(false, "Movies", "storage.notAFile")]
    [InlineData(true, "../etc/passwd", "storage.pathInvalid")]
    [InlineData(false, "../etc/passwd", "storage.pathInvalid")]
    public async Task ResolveAsync_BadPath_ReturnsStorageError(bool local, string path, string code)
    {
        // Arrange
        var root = local ? new StorageRoot(StorageKind.Local, _directory.FullName) : RemoteStorageProvider.Root;

        // Act
        var result = await _world.Resolver.ResolveAsync(root, path, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Error.Code.Should().Be(code);
        _world.Leases.Count.Should().Be(0);
    }

    /// <summary>Verifies that an offline share is reported as offline, and no lease is issued.</summary>
    [Fact]
    public async Task ResolveAsync_RemoteRootOffline_ReturnsOffline()
    {
        // Arrange
        _world.Remote.Offline = true;

        // Act
        var result = await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, "Movies/Alpha.mkv", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
        _world.Leases.Count.Should().Be(0);
    }

    /// <summary>Verifies that a lifetime that is not positive or longer than the maximum is refused.</summary>
    /// <param name="minutes">The lifetime in minutes.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData((24 * 60) + 1)]
    public async Task ResolveAsync_LifetimeOutOfRange_Throws(int minutes)
    {
        // Act
        var act = () => _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, "Movies/Alpha.mkv", TimeSpan.FromMinutes(minutes), TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies that the lease lasts as long as the caller asks, and the default otherwise.</summary>
    [Fact]
    public async Task ResolveAsync_Lifetime_SetsExpiry()
    {
        // Act
        using var lease = (await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, "Movies/Alpha.mkv", TimeSpan.FromHours(3), TestContext.Current.CancellationToken)).Value;

        // Assert
        var issued = _world.Leases.Find(new Uri(lease.Input.Location).Segments[2].TrimEnd('/'), new Uri(lease.Input.Location).Query["?token=".Length..]);
        issued.Should().NotBeNull();
        issued.ExpiresAt.Should().BeCloseTo(TimeProvider.System.GetUtcNow() + TimeSpan.FromHours(3), TimeSpan.FromMinutes(1));
        IMediaInputResolver.DefaultLifetime.Should().Be(TimeSpan.FromHours(1));
    }
}
