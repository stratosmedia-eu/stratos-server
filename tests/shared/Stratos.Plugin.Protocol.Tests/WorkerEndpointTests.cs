// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Protocol.Tests;

/// <summary>Tests the endpoint form the host passes in <see cref="WorkerProtocol.EndpointVariable"/>.</summary>
public sealed class WorkerEndpointTests
{
    /// <summary>Verifies that valid endpoints are read and written back unchanged.</summary>
    /// <param name="text">The endpoint text.</param>
    /// <param name="kind">The expected kind.</param>
    [Theory]
    [InlineData("unix:/run/stratos/plugins/a.sock", WorkerEndpointKind.UnixSocket)]
    [InlineData("npipe:stratos-plugin-0199.a_b", WorkerEndpointKind.NamedPipe)]
    public void TryParse_ValidEndpoint_RoundTrips(string text, WorkerEndpointKind kind)
    {
        // Act
        var parsed = WorkerEndpoint.TryParse(text, out var endpoint);

        // Assert
        parsed.Should().BeTrue();
        endpoint!.Kind.Should().Be(kind);
        endpoint.ToString().Should().Be(text);
    }

    /// <summary>Verifies that anything but a local socket or pipe is refused: no TCP, no relative path, no long path.</summary>
    /// <param name="text">The endpoint text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tcp:127.0.0.1:5000")]
    [InlineData("http://localhost:5000")]
    [InlineData("unix:relative/a.sock")]
    [InlineData("unix:")]
    [InlineData("npipe:")]
    [InlineData(@"npipe:..\other")]
    [InlineData("npipe:with space")]
    [InlineData("unix:/tmp/a\nb.sock")]
    [InlineData("unix:/run/stratos/../../home/a.sock")]
    public void TryParse_InvalidEndpoint_IsRefused(string? text)
    {
        // Act
        var parsed = WorkerEndpoint.TryParse(text, out var endpoint);

        // Assert
        parsed.Should().BeFalse();
        endpoint.Should().BeNull();
    }

    /// <summary>Verifies that a drive-letter socket path counts as absolute on Windows only (elsewhere it would be relative).</summary>
    [Fact]
    public void TryParse_DriveLetterPath_OnlyOnWindows()
    {
        // Act
        var parsed = WorkerEndpoint.TryParse(@"unix:C:\ProgramData\Stratos\a.sock", out _);

        // Assert
        parsed.Should().Be(OperatingSystem.IsWindows());
    }

    /// <summary>Verifies the socket path limit of the smallest supported system (macOS: 104 bytes with the terminating zero).</summary>
    [Fact]
    public void UnixSocket_PathOverTheLimit_IsRefused()
    {
        // Arrange
        var fits = "/" + new string('a', WorkerEndpoint.MaxSocketPathBytes - 1);
        var tooLong = fits + "a";

        // Act
        var act = () => WorkerEndpoint.UnixSocket(tooLong);

        // Assert
        WorkerEndpoint.UnixSocket(fits).Address.Should().Be(fits);
        act.Should().Throw<ArgumentException>();
    }
}
