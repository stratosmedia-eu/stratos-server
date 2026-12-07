// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Auth;

namespace Stratos.MediaServer.Tests.Identity;

/// <summary>Tests the PIN hash keyed with the profile's own PIN key (DECISIONS.md D-16), through the real host.</summary>
public sealed class KeyedPinHasherTests
{
    private const string Pin = "4821";

    /// <summary>
    /// Verifies the first PIN of a profile: a new key is made and stored only wrapped, the hash checks its own PIN and
    /// no other, and neither the hash nor the wrapped key contains the PIN.
    /// </summary>
    [Fact]
    public void Hash_FirstPin_MakesAWrappedKeyAndAHashThatVerifies()
    {
        // Arrange
        using var host = TestHost.Create();
        using var app = host.Build();
        var hasher = app.Services.GetRequiredService<IPinHasher>();

        // Act
        var (key, hash) = hasher.Hash(Pin, pinKey: null);

        // Assert
        hash.Should().StartWith("pin2$").And.NotContain(Pin);
        key.Should().NotBeNullOrWhiteSpace().And.NotContain(Pin);
        Convert.FromBase64String(key).Length.Should().BeGreaterThan(32, "the key is stored wrapped, not as its 32 plain bytes");
        hasher.Verify(Pin, hash, key).Should().BeTrue();
        hasher.Verify("4822", hash, key).Should().BeFalse();
        hasher.Verify("48210", hash, key).Should().BeFalse();
    }

    /// <summary>Verifies that a profile's existing key is used again, with a fresh salt, and that two profiles get different keys.</summary>
    [Fact]
    public void Hash_ExistingKey_KeepsItAndSaltsAgain()
    {
        // Arrange
        using var host = TestHost.Create();
        using var app = host.Build();
        var hasher = app.Services.GetRequiredService<IPinHasher>();
        var (key, first) = hasher.Hash(Pin, null);

        // Act
        var second = hasher.Hash(Pin, key);
        var otherProfile = hasher.Hash(Pin, null);

        // Assert
        second.PinKey.Should().Be(key);
        second.PinHash.Should().NotBe(first);
        hasher.Verify(Pin, second.PinHash, key).Should().BeTrue();
        otherProfile.PinKey.Should().NotBe(key);
        hasher.Verify(Pin, first, otherProfile.PinKey).Should().BeFalse("a hash only checks with its own profile's key");
    }

    /// <summary>Verifies that a restart on the same data directory unwraps the stored key: stored PINs keep working.</summary>
    [Fact]
    public void Verify_AfterARestart_AcceptsAPinOfTheFirstStart()
    {
        // Arrange
        using var first = TestHost.Create();
        PinHashResult stored;
        using (var app = first.Build())
        {
            stored = app.Services.GetRequiredService<IPinHasher>().Hash(Pin, null);
        }

        // Act
        using var second = TestHost.Create($"--Stratos:DataDir={first.DataDir}");
        using var restarted = second.Build();
        var accepted = restarted.Services.GetRequiredService<IPinHasher>().Verify(Pin, stored.PinHash, stored.PinKey);

        // Assert
        accepted.Should().BeTrue();
    }

    /// <summary>
    /// Verifies the point of wrapping: the key and hash taken from one server's database cannot be tested on another
    /// server, and setting a PIN there with that unreadable key makes a new key instead of failing.
    /// </summary>
    [Fact]
    public void VerifyAndHash_KeyOfAnotherServer_IsUnreadableAndReplaced()
    {
        // Arrange
        using var home = TestHost.Create();
        using var elsewhere = TestHost.Create();
        using var homeApp = home.Build();
        using var otherApp = elsewhere.Build();
        var stored = homeApp.Services.GetRequiredService<IPinHasher>().Hash(Pin, null);
        var other = otherApp.Services.GetRequiredService<IPinHasher>();

        // Act
        var accepted = other.Verify(Pin, stored.PinHash, stored.PinKey);
        var renewed = other.Hash(Pin, stored.PinKey);

        // Assert
        accepted.Should().BeFalse();
        renewed.PinKey.Should().NotBe(stored.PinKey);
        other.Verify(Pin, renewed.PinHash, renewed.PinKey).Should().BeTrue();
    }

    /// <summary>Verifies that a stored hash or key of another shape is simply wrong, never an exception.</summary>
    /// <param name="hash">The stored hash, or <c>null</c> to use a good one.</param>
    /// <param name="key">The stored key, or <c>null</c> to use a good one.</param>
    [Theory]
    [InlineData("", null)]
    [InlineData("pin-hash", null)]
    [InlineData("pin1$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=", null)]
    [InlineData("pin2$AAAAAAAAAAAAAAAAAAAAAA==", null)]
    [InlineData("pin2$not base64$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=", null)]
    [InlineData("pin2$AAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=", null)]
    [InlineData("pin2$AAAAAAAAAAAAAAAAAAAAAA==$AAAA", null)]
    [InlineData(null, "")]
    [InlineData(null, "not base64!")]
    [InlineData(null, "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    public void Verify_StoredValueOfAnotherShape_ReturnsFalse(string? hash, string? key)
    {
        // Arrange
        using var host = TestHost.Create();
        using var app = host.Build();
        var hasher = app.Services.GetRequiredService<IPinHasher>();
        var good = hasher.Hash(Pin, null);

        // Act
        var accepted = hasher.Verify(Pin, hash ?? good.PinHash, key ?? good.PinKey);

        // Assert
        accepted.Should().BeFalse();
    }
}
