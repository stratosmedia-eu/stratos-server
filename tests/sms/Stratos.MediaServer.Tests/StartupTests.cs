// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Tests;

/// <summary>Tests how the host reports a start-up that cannot succeed.</summary>
public sealed class StartupTests
{
    /// <summary>Verifies that invalid configuration returns exit code 1 and one readable line instead of an exception trace.</summary>
    [Fact]
    public async Task RunAsync_InvalidPort_ReturnsOneWithAOneLineMessage()
    {
        // Arrange
        var dataDir = Path.Combine(Path.GetTempPath(), "stratos-tests", Guid.CreateVersion7().ToString("N"));
        using var error = new StringWriter();
        string[] args =
        [
            "--environment=Testing",
            $"--Stratos:DataDir={dataDir}",
            "--Stratos:HttpPort=70000",
            "--Database:ConnectionString=Host=unused.invalid",
        ];

        try
        {
            // Act
            var exitCode = await StratosHost.RunAsync(args, error);

            // Assert
            exitCode.Should().Be(1);
            error.ToString().Should().StartWith("Stratos could not start:").And.Contain("Stratos:HttpPort");
            error.ToString().TrimEnd().Split('\n').Should().HaveCount(1);
        }
        finally
        {
            if (Directory.Exists(dataDir))
            {
                Directory.Delete(dataDir, recursive: true);
            }
        }
    }
}
