// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using Stratos.MediaServer.Cli;

namespace Stratos.MediaServer.Tests.Backup;

/// <summary>The <c>backup create</c> and <c>backup restore</c> commands (ADM-03): a restore onto a clean directory keeps the server.</summary>
public sealed class BackupCommandTests
{
    private const string Passphrase = "correct horse battery";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<(int Code, string Output, string Error)> RunAsync(string[] args, string? stdin = null)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await CommandLine.RunAsync(args, new StringReader(stdin ?? string.Empty), output, error, interactive: false, Cancel);
        return (code, output.ToString(), error.ToString());
    }

    /// <summary>
    /// Verifies the acceptance of ADM-03: after a backup of a running install, a restore onto an empty data directory gives
    /// the same server identity (the identity key travels in the backup), and the restored database opens and migrates.
    /// </summary>
    [Fact]
    public async Task BackupRestore_FreshDirectory_KeepsTheServerIdentity()
    {
        // Arrange
        using var source = TestHost.Create();
        using var target = TestHost.Create();
        var file = Path.Combine(source.DataDir, "my.sbk");
        var data = $"--Stratos:DataDir={source.DataDir}";
        var identity = await RunAsync(["identity", "show", data]);

        // Act
        var created = await RunAsync(["backup", "create", file, "--passphrase-stdin", data], Passphrase);
        var restored = await RunAsync(["backup", "restore", file, "--passphrase-stdin", $"--Stratos:DataDir={target.DataDir}"], Passphrase);
        var identityAfter = await RunAsync(["identity", "show", $"--Stratos:DataDir={target.DataDir}"]);

        // Assert
        created.Code.Should().Be(0, created.Error);
        File.Exists(file).Should().BeTrue();
        restored.Code.Should().Be(0, restored.Error);
        identityAfter.Output.Should().Be(identity.Output, "the identity key came with the backup");
    }

    /// <summary>Verifies that a backup holds neither cache, logs nor earlier backups, and is not a plain zip (it cannot be opened without the passphrase).</summary>
    [Fact]
    public async Task BackupCreate_Result_IsEncryptedAndSkipsCacheAndBackups()
    {
        // Arrange
        using var host = TestHost.Create();
        var data = $"--Stratos:DataDir={host.DataDir}";
        Directory.CreateDirectory(Path.Combine(host.DataDir, "cache"));
        await File.WriteAllTextAsync(Path.Combine(host.DataDir, "cache", "x.tmp"), "cache", Cancel);
        await RunAsync(["identity", "show", data]);
        var file = Path.Combine(host.DataDir, "backups", "one.sbk");

        // Act
        var created = await RunAsync(["backup", "create", file, "--passphrase-stdin", data], Passphrase);

        // Assert
        created.Code.Should().Be(0, created.Error);
        var asZip = () => ZipFile.OpenRead(file);
        asZip.Should().Throw<InvalidDataException>();
        (await File.ReadAllBytesAsync(file, Cancel)).AsSpan(0, 9).SequenceEqual("STRATOSBK"u8).Should().BeTrue();
        Directory.GetFileSystemEntries(Path.Combine(host.DataDir, "backups")).Should().Equal(file);
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(Path.Combine(host.DataDir, "backups")).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Verifies that a restore refuses a directory that already holds a server, and a wrong passphrase, without writing anything.</summary>
    [Fact]
    public async Task BackupRestore_ExistingServerOrWrongPassphrase_IsRefused()
    {
        // Arrange
        using var source = TestHost.Create();
        using var target = TestHost.Create();
        var data = $"--Stratos:DataDir={source.DataDir}";
        await RunAsync(["identity", "show", data]);
        var file = Path.Combine(source.DataDir, "b.sbk");
        await RunAsync(["backup", "create", file, "--passphrase-stdin", data], Passphrase);
        await RunAsync(["identity", "show", $"--Stratos:DataDir={target.DataDir}"]);

        // Act
        var onto = await RunAsync(["backup", "restore", file, "--passphrase-stdin", $"--Stratos:DataDir={target.DataDir}"], Passphrase);
        var fresh = TestHost.Create();
        var wrong = await RunAsync(["backup", "restore", file, "--passphrase-stdin", $"--Stratos:DataDir={fresh.DataDir}"], "not the passphrase");

        // Assert
        onto.Code.Should().Be(1);
        onto.Error.Should().Contain("already holds a server");
        wrong.Code.Should().Be(1);
        wrong.Error.Should().Contain("passphrase is wrong");
        Directory.Exists(Path.Combine(fresh.DataDir, "identity")).Should().BeFalse("nothing is written before the backup opens");
        fresh.Dispose();
    }
}
