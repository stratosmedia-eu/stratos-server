// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Cli;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Identity.Tokens;

namespace Stratos.MediaServer.Tests.Identity;

/// <summary>Tests the server key ring (D-39, PQ-02): the upgrade from <c>server.key</c>, the purpose rules, the file, and the CLI steps.</summary>
public sealed class ServerKeyRingTests
{
    private static readonly KeyPurpose[] _allPurposes = Enum.GetValues<KeyPurpose>();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that a data directory from before the key ring (only <c>server.id</c> and <c>server.key</c>) upgrades in
    /// place: the ring's one key is the old key, active for every purpose, with the same public key and key ID.
    /// </summary>
    [Fact]
    public void Build_DataDirectoryWithoutKeyRing_MakesServerKeyTheFirstEntry()
    {
        // Arrange: a server of today, then its key ring removed, as a data directory of an older version has none
        using var first = TestHost.Create();
        var (publicKey, keyId) = Read(first, identity => (identity.PublicKey, EdDsaSecurityKey.KeyIdOf(identity)));
        File.Delete(RingPath(first));
        using var second = Restart(first);

        // Act
        var (entries, upgradedKey) = Read(second, identity => (identity.KeyRing, identity.PublicKey));

        // Assert
        upgradedKey.Should().Be(publicKey);
        entries.Should().ContainSingle().Which.Should().BeEquivalentTo(new KeyRingEntry("EdDSA", keyId, publicKey, _allPurposes.ToHashSet()));
        File.Exists(KeyPath(first)).Should().BeTrue("server.key stays for an older server version");
    }

    /// <summary>Verifies that a new key is inactive, and that activating it for one purpose moves only that purpose to it.</summary>
    [Fact]
    public void Activate_AddedKeyForStream_MovesOnlyStream()
    {
        // Arrange
        using var host = TestHost.Create();
        using var ring = OpenRing(host);
        var added = ring.AddKey();

        // Act
        var found = ring.Activate(added.KeyId, KeyPurpose.Stream);

        // Assert
        added.ActiveFor.Should().BeEmpty();
        found.Should().BeTrue();
        ring.Entries[0].ActiveFor.Should().BeEquivalentTo([KeyPurpose.Token, KeyPurpose.Checkpoint, KeyPurpose.Catalog]);
        ring.Entries[1].ActiveFor.Should().BeEquivalentTo([KeyPurpose.Stream]);
    }

    /// <summary>Verifies that activating a key ID the ring does not hold changes nothing.</summary>
    [Fact]
    public void Activate_UnknownKeyId_ReturnsFalseAndKeepsTheRing()
    {
        // Arrange
        using var host = TestHost.Create();
        using var ring = OpenRing(host);

        // Act
        var found = ring.Activate("0123456789abcdef", KeyPurpose.Token);

        // Assert
        found.Should().BeFalse();
        ring.Entries.Should().ContainSingle().Which.ActiveFor.Should().BeEquivalentTo(_allPurposes);
    }

    /// <summary>
    /// Verifies the CLI steps: <c>keys add</c> writes an inactive key, <c>keys activate</c> makes it the token key, and the
    /// next start signs with it while the first key stays in the ring for the other purposes.
    /// </summary>
    [Fact]
    public async Task RunAsync_KeysAddThenActivateForToken_NextStartSignsWithTheNewKey()
    {
        // Arrange
        using var first = TestHost.Create();
        var oldKey = Read(first, identity => identity.PublicKey);
        var dataDir = $"--Stratos:DataDir={first.DataDir}";
        using var added = new StringWriter();
        (await CommandLine.RunAsync(["keys", "add", dataDir], TextReader.Null, added, TextWriter.Null, interactive: false, Cancel)).Should().Be(0);
        var newKeyId = added.ToString().Split(' ')[2];

        // Act
        var code = await CommandLine.RunAsync(["keys", "activate", newKeyId, "token", dataDir], TextReader.Null, TextWriter.Null, TextWriter.Null, interactive: false, Cancel);
        using var second = Restart(first);
        var (entries, publicKey, keyId) = Read(second, identity => (identity.KeyRing, identity.PublicKey, EdDsaSecurityKey.KeyIdOf(identity)));

        // Assert
        code.Should().Be(0);
        keyId.Should().Be(newKeyId);
        publicKey.Should().NotBe(oldKey);
        entries.Should().HaveCount(2);
        entries[0].PublicKey.Should().Be(oldKey);
        entries[0].ActiveFor.Should().BeEquivalentTo([KeyPurpose.Stream, KeyPurpose.Checkpoint, KeyPurpose.Catalog]);
        entries[1].ActiveFor.Should().BeEquivalentTo([KeyPurpose.Token]);
    }

    /// <summary>Verifies that the CLI refuses an unknown purpose and an unknown key ID, and changes nothing.</summary>
    /// <param name="keyId">The key ID on the command line (<c>first</c>: the server's own key).</param>
    /// <param name="purpose">The purpose on the command line.</param>
    /// <param name="expected">The exit code: 2 for a wrong command line, 1 for a key that does not exist.</param>
    [Theory]
    [InlineData("first", "everything", 2)]
    [InlineData("first", "0", 2)]
    [InlineData("0123456789abcdef", "token", 1)]
    public async Task RunAsync_KeysActivateWrongArguments_FailsAndKeepsTheRing(string keyId, string purpose, int expected)
    {
        // Arrange
        using var host = TestHost.Create();
        var firstKeyId = Read(host, EdDsaSecurityKey.KeyIdOf);
        var before = File.ReadAllBytes(RingPath(host));

        // Act
        var code = await CommandLine.RunAsync(
            ["keys", "activate", keyId == "first" ? firstKeyId : keyId, purpose, $"--Stratos:DataDir={host.DataDir}"],
            TextReader.Null, TextWriter.Null, TextWriter.Null, interactive: false, Cancel);

        // Assert
        code.Should().Be(expected);
        File.ReadAllBytes(RingPath(host)).Should().Equal(before);
    }

    /// <summary>Verifies that the ring file starts with its format byte, is for the owner only, and holds no private key in plain form.</summary>
    [Fact]
    public void Build_NewServer_WritesAVersionedEncryptedRing()
    {
        // Arrange
        using var host = TestHost.Create();
        byte[] privateKey;
        using (var app = host.Build())
        {
            app.Services.GetRequiredService<ServerIdentity>();
            privateKey = app.Services.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector(ServerIdentity.ProtectorPurpose)
                .Unprotect(File.ReadAllBytes(KeyPath(host)));
        }

        // Act
        var ring = File.ReadAllBytes(RingPath(host));

        // Assert
        ring[0].Should().Be(ServerKeyRing.FormatVersion);
        ring.AsSpan().IndexOf(privateKey).Should().Be(-1, "the key ring is encrypted");
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(RingPath(host)).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>Verifies that a ring file of an unknown format stops the start instead of being replaced.</summary>
    [Fact]
    public void Build_RingOfUnknownFormat_ThrowsAndKeepsTheFile()
    {
        // Arrange
        using var first = TestHost.Create();
        Read(first, identity => identity.Id);
        var ring = File.ReadAllBytes(RingPath(first));
        ring[0] = 99;
        File.WriteAllBytes(RingPath(first), ring);
        using var second = Restart(first);

        // Act
        var act = () => Read(second, identity => identity.Id);

        // Assert
        act.Should().Throw<ServerIdentityException>().WithMessage("*server.keyring*format 99*");
        File.ReadAllBytes(RingPath(first)).Should().Equal(ring);
    }

    /// <summary>Verifies that a readable ring whose first key is not the key of <c>server.key</c> stops the start.</summary>
    [Fact]
    public void Build_RingStartingWithAnotherKey_Throws()
    {
        // Arrange: a ring made from a random key with this server's Data Protection keys, put in place of the real one
        using var first = TestHost.Create();
        var scratch = Directory.CreateTempSubdirectory("stratos-ring-");
        try
        {
            using (var app = first.Build())
            {
                app.Services.GetRequiredService<ServerIdentity>();
                using var other = ServerKeyRing.Open(scratch.FullName, () => RandomNumberGenerator.GetBytes(32), app.Services.GetRequiredService<IDataProtectionProvider>());
            }

            File.Copy(Path.Combine(scratch.FullName, ServerKeyRing.FileName), RingPath(first), overwrite: true);
        }
        finally
        {
            scratch.Delete(recursive: true);
        }

        using var second = Restart(first);

        // Act
        var act = () => Read(second, identity => identity.Id);

        // Assert
        act.Should().Throw<ServerIdentityException>().WithMessage("*key ring*does not belong*server.key*");
    }

    private static T Read<T>(TestHost host, Func<ServerIdentity, T> read)
    {
        using var app = host.Build();
        return read(app.Services.GetRequiredService<ServerIdentity>());
    }

    private static ServerKeyRing OpenRing(TestHost host)
    {
        using var app = host.Build();
        app.Services.GetRequiredService<ServerIdentity>();
        return ServerKeyRing.Open(
            Path.Combine(host.DataDir, ServerIdentity.DirectoryName),
            () => throw new InvalidOperationException("The ring exists."),
            app.Services.GetRequiredService<IDataProtectionProvider>());
    }

    private static TestHost Restart(TestHost first) => TestHost.Create($"--Stratos:DataDir={first.DataDir}");

    private static string KeyPath(TestHost host) => Path.Combine(host.DataDir, ServerIdentity.DirectoryName, ServerIdentity.KeyFileName);

    private static string RingPath(TestHost host) => Path.Combine(host.DataDir, ServerIdentity.DirectoryName, ServerKeyRing.FileName);
}
