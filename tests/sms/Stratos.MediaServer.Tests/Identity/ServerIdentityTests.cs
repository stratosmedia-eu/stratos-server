// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSec.Cryptography;
using Stratos.MediaServer.Identity;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Identity;

/// <summary>
/// Tests for the server identity (AUTH-01): the Ed25519 key pair, its encrypted file, and what happens when
/// that file cannot be read.
/// </summary>
public sealed class ServerIdentityTests
{
    private static readonly byte[] _message = Encoding.UTF8.GetBytes("stratos");

    /// <summary>Verifies that the first start creates the identifier, the key file, and a 32-byte public key.</summary>
    [Fact]
    public void Build_FirstStart_CreatesTheIdentity()
    {
        // Arrange
        using var host = TestHost.Create();

        // Act
        using var app = host.Build();
        var identity = app.Services.GetRequiredService<IServerIdentity>();

        // Assert
        identity.Id.Should().NotBeEmpty();
        identity.Id.Version.Should().Be(7);
        identity.PublicKey.Should().HaveLength(43).And.MatchRegex("^[A-Za-z0-9_-]+$");
        Base64Url.DecodeFromChars(identity.PublicKey).Should().HaveCount(32);
        File.Exists(KeyPath(host)).Should().BeTrue();
        File.ReadAllText(IdPath(host)).Should().Be(identity.Id.ToString("D"));
    }

    /// <summary>Verifies the acceptance rule: a restart keeps the same identifier and the same key pair.</summary>
    [Fact]
    public void Build_Restart_KeepsTheSameIdentity()
    {
        // Arrange
        using var first = TestHost.Create();
        Guid id;
        string publicKey;
        byte[] signature;
        using (var app = first.Build())
        {
            var identity = app.Services.GetRequiredService<IServerIdentity>();
            (id, publicKey, signature) = (identity.Id, identity.PublicKey, identity.Sign(_message));
        }

        var keyFile = File.ReadAllBytes(KeyPath(first));
        using var second = Restart(first);

        // Act
        using var restarted = second.Build();
        var loaded = restarted.Services.GetRequiredService<IServerIdentity>();

        // Assert
        loaded.Id.Should().Be(id);
        loaded.PublicKey.Should().Be(publicKey);
        loaded.Verify(_message, signature).Should().BeTrue("the restarted server holds the same private key");
        File.ReadAllBytes(KeyPath(first)).Should().Equal(keyFile, "the key file is only read after the first start");
    }

    /// <summary>Verifies that <c>system/info</c> publishes the public key of the key pair that signs.</summary>
    [Fact]
    public async Task GetInfo_Always_ReturnsThePublicKeyThatVerifiesTheServersSignatures()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        var signature = running.App.Services.GetRequiredService<IServerIdentity>().Sign(_message);

        // Act
        var info = await running.Client.GetFromJsonAsync<ServerInfoDto>("/api/v1/system/info", TestContext.Current.CancellationToken);

        // Assert: checked with the library directly, the way a client would
        var publicKey = PublicKey.Import(SignatureAlgorithm.Ed25519, Base64Url.DecodeFromChars(info!.PublicKey), KeyBlobFormat.RawPublicKey);
        signature.Should().HaveCount(64);
        SignatureAlgorithm.Ed25519.Verify(publicKey, _message, signature).Should().BeTrue();
    }

    /// <summary>Verifies that a signature only verifies for the data it was made for.</summary>
    [Fact]
    public void Verify_TamperedDataOrSignature_ReturnsFalse()
    {
        // Arrange
        using var host = TestHost.Create();
        using var app = host.Build();
        var identity = app.Services.GetRequiredService<IServerIdentity>();
        var signature = identity.Sign(_message);
        var tampered = (byte[])signature.Clone();
        tampered[0] ^= 0x01;

        // Act and assert
        identity.Verify(_message, signature).Should().BeTrue();
        identity.Verify(Encoding.UTF8.GetBytes("Stratos"), signature).Should().BeFalse();
        identity.Verify(_message, tampered).Should().BeFalse();
        identity.Verify(_message, signature.AsSpan(0, 63)).Should().BeFalse();
        identity.Verify(_message, []).Should().BeFalse();
    }

    /// <summary>Verifies that two servers have different identities and do not accept each other's signatures.</summary>
    [Fact]
    public void Verify_SignatureOfAnotherServer_ReturnsFalse()
    {
        // Arrange
        using var hostA = TestHost.Create();
        using var hostB = TestHost.Create();
        using var appA = hostA.Build();
        using var appB = hostB.Build();
        var serverA = appA.Services.GetRequiredService<IServerIdentity>();
        var serverB = appB.Services.GetRequiredService<IServerIdentity>();

        // Act
        var accepted = serverB.Verify(_message, serverA.Sign(_message));

        // Assert
        accepted.Should().BeFalse();
        serverB.PublicKey.Should().NotBe(serverA.PublicKey);
        serverB.Id.Should().NotBe(serverA.Id);
    }

    /// <summary>
    /// Verifies the acceptance rule: a key file that cannot be read stops the start-up with a clear error and
    /// is left as it is, not replaced by a new key.
    /// </summary>
    /// <param name="damage">How the key file is damaged.</param>
    [Theory]
    [InlineData("garbage")]
    [InlineData("empty")]
    [InlineData("truncated")]
    [InlineData("bit-flip")]
    public void Build_KeyFileDamaged_ThrowsAndKeepsTheFile(string damage)
    {
        // Arrange
        using var first = TestHost.Create();
        BuildAndStop(first);
        var original = File.ReadAllBytes(KeyPath(first));
        var damaged = damage switch
        {
            "garbage" => Encoding.UTF8.GetBytes("not a key"),
            "empty" => [],
            "truncated" => original[..(original.Length / 2)],
            _ => [.. original[..^1], (byte)(original[^1] ^ 0x01)],
        };
        File.WriteAllBytes(KeyPath(first), damaged);
        using var second = Restart(first);

        // Act
        var act = () => second.Build();

        // Assert
        act.Should().Throw<ServerIdentityException>().WithMessage("*server.key*cannot be decrypted*backup*");
        File.ReadAllBytes(KeyPath(first)).Should().Equal(damaged);
    }

    /// <summary>Verifies that a key file without its key ring is an error too: the key ring is part of the identity's backup.</summary>
    [Fact]
    public void Build_KeyRingLost_ThrowsAndKeepsTheKeyFile()
    {
        // Arrange
        using var first = TestHost.Create();
        BuildAndStop(first);
        var original = File.ReadAllBytes(KeyPath(first));
        Directory.Delete(Path.Combine(first.DataDir, "keys"), recursive: true);
        using var second = Restart(first);

        // Act
        var act = () => second.Build();

        // Assert
        act.Should().Throw<ServerIdentityException>().WithMessage("*key ring*");
        File.ReadAllBytes(KeyPath(first)).Should().Equal(original);
    }

    /// <summary>Verifies that a payload of the right key ring but for another purpose is not accepted as the server key.</summary>
    [Fact]
    public void Build_KeyFileProtectedForAnotherPurpose_Throws()
    {
        // Arrange
        using var first = TestHost.Create();
        using (var app = first.Build())
        {
            var other = app.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Something.Else");
            File.WriteAllBytes(KeyPath(first), other.Protect(new byte[32]));
        }

        using var second = Restart(first);

        // Act
        var act = () => second.Build();

        // Assert
        act.Should().Throw<ServerIdentityException>();
    }

    /// <summary>Verifies that a decryptable file that holds no Ed25519 private key is refused.</summary>
    [Fact]
    public void Build_KeyFileHoldsNoPrivateKey_Throws()
    {
        // Arrange
        using var first = TestHost.Create();
        using (var app = first.Build())
        {
            var protector = app.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(ServerIdentity.ProtectorPurpose);
            File.WriteAllBytes(KeyPath(first), protector.Protect(new byte[7]));
        }

        using var second = Restart(first);

        // Act
        var act = () => second.Build();

        // Assert
        act.Should().Throw<ServerIdentityException>().WithMessage("*does not hold an Ed25519 private key*");
    }

    /// <summary>Verifies that a damaged or missing identifier next to a key is an error, not a new identifier.</summary>
    /// <param name="content">The content of <c>server.id</c>, or <c>null</c> to delete the file.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void Build_IdentifierDamagedOrMissing_Throws(string? content)
    {
        // Arrange
        using var first = TestHost.Create();
        BuildAndStop(first);
        if (content is null)
        {
            File.Delete(IdPath(first));
        }
        else
        {
            File.WriteAllText(IdPath(first), content);
        }

        using var second = Restart(first);

        // Act
        var act = () => second.Build();

        // Assert
        act.Should().Throw<ServerIdentityException>().WithMessage("*server.id*");
    }

    /// <summary>
    /// Verifies the upgrade from a server that only had an identifier: the identifier stays, a key is created,
    /// and the log says so as a warning.
    /// </summary>
    [Fact]
    public void Build_IdentifierWithoutKey_KeepsTheIdentifierAndWarns()
    {
        // Arrange
        using var host = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs);
        var id = Guid.CreateVersion7();
        Directory.CreateDirectory(Path.GetDirectoryName(IdPath(host))!);
        File.WriteAllText(IdPath(host), id.ToString("D"));

        // Act
        using var app = host.Build();
        var identity = app.Services.GetRequiredService<IServerIdentity>();

        // Assert
        identity.Id.Should().Be(id);
        identity.PublicKey.Should().HaveLength(43);
        logs.Entries.Should().ContainSingle(entry => entry.Category == typeof(ServerIdentity).FullName)
            .Which.Level.Should().Be(LogLevel.Warning);
    }

    /// <summary>Verifies that a damaged key file ends the start-up with one line and exit code 1.</summary>
    [Fact]
    public async Task RunAsync_KeyFileDamaged_ReturnsOneWithAOneLineMessage()
    {
        // Arrange
        using var first = TestHost.Create();
        BuildAndStop(first);
        File.WriteAllText(KeyPath(first), "damaged");
        using var error = new StringWriter();

        // Act
        var exitCode = await StratosHost.RunAsync(["--environment=Testing", $"--Stratos:DataDir={first.DataDir}"], error);

        // Assert
        exitCode.Should().Be(1);
        error.ToString().Should().StartWith("Stratos could not start:").And.Contain("server.key");
        error.ToString().TrimEnd().Split('\n').Should().HaveCount(1);
    }

    /// <summary>Verifies that only the account running the server can reach the key file and the key ring.</summary>
    [Fact]
    public void Build_OnUnix_RestrictsTheIdentityAndKeyRingToTheOwner()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no permission modes; the data directory's access list applies.");

        // Arrange
        using var host = TestHost.Create();

        // Act
        BuildAndStop(host);

        // Assert
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode OwnerOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            File.GetUnixFileMode(KeyPath(host)).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.GetUnixFileMode(Path.GetDirectoryName(KeyPath(host))!).Should().Be(OwnerOnlyDirectory);
            File.GetUnixFileMode(Path.Combine(host.DataDir, "keys")).Should().Be(OwnerOnlyDirectory);
        }
    }

    /// <summary>Verifies that folders that already exist with wider permissions are tightened at start-up.</summary>
    [Fact]
    public void Build_OnUnixWithOpenFolders_TightensThem()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no permission modes; the data directory's access list applies.");

        // Arrange
        using var first = TestHost.Create();
        BuildAndStop(first);
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode Open = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
            File.SetUnixFileMode(Path.GetDirectoryName(KeyPath(first))!, Open);
            File.SetUnixFileMode(KeyPath(first), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            using var second = Restart(first);

            // Act
            BuildAndStop(second);

            // Assert
            File.GetUnixFileMode(Path.GetDirectoryName(KeyPath(first))!).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.GetUnixFileMode(KeyPath(first)).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>
    /// Verifies that the private key is never logged (01.4), neither when it is created nor when it is loaded,
    /// at the most verbose level, in the log providers or the log file; that the key file does not hold it in
    /// plain form; and that serializing the identity does not write it.
    /// </summary>
    [Fact]
    public async Task Identity_CreatedLoadedAndUsed_NeverExposesThePrivateKey()
    {
        // Arrange
        string[] verbose = ["--Logging:LogLevel:Default=Trace", "--Logging:LogLevel:Microsoft.AspNetCore=Trace"];
        using var logs = new CollectingLoggerProvider();
        using var first = TestHost.Create(verbose);
        first.Builder.Logging.AddProvider(logs);
        byte[] privateKey;
        string serialized;

        // Act: first start (create), requests, signing; then a restart (load)
        await using (var running = await first.StartAsync(cancellationToken: TestContext.Current.CancellationToken))
        {
            await running.Client.GetStringAsync("/api/v1/system/info", TestContext.Current.CancellationToken);
            var identity = running.App.Services.GetRequiredService<ServerIdentity>();
            identity.Sign(_message);
            serialized = JsonSerializer.Serialize(identity) + identity;
            privateKey = running.App.Services.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector(ServerIdentity.ProtectorPurpose)
                .Unprotect(File.ReadAllBytes(KeyPath(first)));
        }

        using var second = TestHost.Create([$"--Stratos:DataDir={first.DataDir}", .. verbose]);
        second.Builder.Logging.AddProvider(logs);
        await using (await second.StartAsync(cancellationToken: TestContext.Current.CancellationToken))
        {
        }

        // Assert
        privateKey.Should().HaveCount(32);
        var written = new StringBuilder(serialized);
        foreach (var entry in logs.Entries)
        {
            written.AppendLine(entry.Message).AppendLine(entry.Exception?.ToString());
        }

        foreach (var file in Directory.EnumerateFiles(Path.Combine(first.DataDir, "logs")))
        {
            written.AppendLine(await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        }

        var output = written.ToString();
        logs.Entries.Where(entry => entry.Category == typeof(ServerIdentity).FullName).Should().HaveCount(2, "one entry for the created and one for the loaded identity");
        output.Should().NotContainAny(
            Convert.ToBase64String(privateKey),
            Base64Url.EncodeToString(privateKey),
            Convert.ToHexString(privateKey),
            Convert.ToHexStringLower(privateKey));
        File.ReadAllBytes(KeyPath(first)).AsSpan().IndexOf(privateKey).Should().Be(-1, "the key file is encrypted");
    }

    private static void BuildAndStop(TestHost host)
    {
        using var app = host.Build();
    }

    private static TestHost Restart(TestHost first) => TestHost.Create($"--Stratos:DataDir={first.DataDir}");

    private static string KeyPath(TestHost host) => Path.Combine(host.DataDir, "identity", "server.key");

    private static string IdPath(TestHost host) => Path.Combine(host.DataDir, "identity", "server.id");
}
