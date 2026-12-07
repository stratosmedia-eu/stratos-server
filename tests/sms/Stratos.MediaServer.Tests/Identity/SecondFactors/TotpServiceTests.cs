// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.DataProtection;
using Stratos.Core.Auth.SecondFactors;
using Stratos.Core.Ids;
using Stratos.MediaServer.Identity.SecondFactors;

namespace Stratos.MediaServer.Tests.Identity.SecondFactors;

/// <summary>Tests enrolment and checking of an authenticator app (2FA-01) with a real Data Protection provider.</summary>
public sealed class TotpServiceTests
{
    private readonly Guid _accountId = Guid.CreateVersion7();
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 10, 22, 19, 0, 10, TimeSpan.Zero));
    private readonly MemoryStore _store = new();
    private readonly TotpService _service;

    /// <summary>Initializes the service under test.</summary>
    public TotpServiceTests() =>
        _service = new TotpService(_store, new EphemeralDataProtectionProvider(), new UuidV7Generator(TimeProvider.System), _clock);

    /// <summary>Verifies that enrolment returns a 160-bit secret in Base32 and stores it only encrypted.</summary>
    [Fact]
    public async Task EnrolAsync_NewAccount_ReturnsSecretOnceAndStoresItEncrypted()
    {
        // Act
        var enrolled = await _service.EnrolAsync(_accountId, TestContext.Current.CancellationToken);

        // Assert
        enrolled.IsSuccess.Should().BeTrue();
        enrolled.Value.Should().MatchRegex("^[A-Z2-7]{32}$");
        var stored = _store.Factor!;
        stored.ProtectedSecret.AsSpan().IndexOf(Decode(enrolled.Value)).Should().Be(-1, "the secret is stored encrypted");
        stored.LastUsedStep.Should().BeNull();
    }

    /// <summary>Verifies that a second enrolment is refused and keeps the first secret.</summary>
    [Fact]
    public async Task EnrolAsync_AlreadyEnrolled_IsRefused()
    {
        // Arrange
        var first = await _service.EnrolAsync(_accountId, TestContext.Current.CancellationToken);

        // Act
        var second = await _service.EnrolAsync(_accountId, TestContext.Current.CancellationToken);

        // Assert
        second.Error.Should().Be(SecondFactorErrors.AlreadyEnrolled);
        (await _service.VerifyAsync(_accountId, CodeNow(first.Value), TestContext.Current.CancellationToken)).Should().BeTrue();
    }

    /// <summary>Verifies that the current code is accepted once, and the same code a second time is refused (replay).</summary>
    [Fact]
    public async Task VerifyAsync_SameCodeTwice_OnlyFirstAccepted()
    {
        // Arrange
        var secret = (await _service.EnrolAsync(_accountId, TestContext.Current.CancellationToken)).Value;
        var code = CodeNow(secret);

        // Act
        var first = await _service.VerifyAsync(_accountId, code, TestContext.Current.CancellationToken);
        var replay = await _service.VerifyAsync(_accountId, code, TestContext.Current.CancellationToken);

        // Assert
        (first, replay).Should().Be((true, false));
    }

    /// <summary>Verifies that a code two steps old, a wrong code, and an account without an app are refused.</summary>
    [Fact]
    public async Task VerifyAsync_OldWrongOrNotEnrolled_IsRefused()
    {
        // Arrange
        var secret = (await _service.EnrolAsync(_accountId, TestContext.Current.CancellationToken)).Value;
        var old = Totp.Code(Decode(secret), Totp.StepAt(_clock.GetUtcNow()) - 2);
        var wrong = CodeNow(secret) == "000000" ? "111111" : "000000";

        // Act and assert
        (await _service.VerifyAsync(_accountId, old, TestContext.Current.CancellationToken)).Should().BeFalse();
        (await _service.VerifyAsync(_accountId, wrong, TestContext.Current.CancellationToken)).Should().BeFalse();
        (await _service.VerifyAsync(Guid.CreateVersion7(), CodeNow(secret), TestContext.Current.CancellationToken)).Should().BeFalse();
    }

    /// <summary>Verifies that a secret this server can no longer decrypt (another key ring) verifies nothing instead of throwing.</summary>
    [Fact]
    public async Task VerifyAsync_SecretOfAnotherKeyRing_ReturnsFalse()
    {
        // Arrange
        var secret = (await _service.EnrolAsync(_accountId, TestContext.Current.CancellationToken)).Value;
        var other = new TotpService(_store, new EphemeralDataProtectionProvider(), new UuidV7Generator(TimeProvider.System), _clock);

        // Act
        var verified = await other.VerifyAsync(_accountId, CodeNow(secret), TestContext.Current.CancellationToken);

        // Assert
        verified.Should().BeFalse();
    }

    private string CodeNow(string base32) => Totp.Code(Decode(base32), Totp.StepAt(_clock.GetUtcNow()));

    // RFC 4648 Base32 without padding; the server never decodes, an authenticator app does.
    private static byte[] Decode(string text)
    {
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var character in text)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(character, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }

        return [.. bytes];
    }

    /// <summary>One account's factor in memory, with the store's replay rule.</summary>
    private sealed class MemoryStore : ISecondFactorStore
    {
        public TotpFactor? Factor { get; private set; }

        public Task<bool> AddTotpAsync(TotpFactor factor, CancellationToken cancellationToken = default)
        {
            if (Factor is not null)
            {
                return Task.FromResult(false);
            }

            Factor = factor;
            return Task.FromResult(true);
        }

        public Task<TotpFactor?> FindTotpAsync(Guid accountId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Factor?.AccountId == accountId ? Factor : null);

        public Task<bool> TryUseStepAsync(Guid factorId, long timeStep, DateTimeOffset usedAt, CancellationToken cancellationToken = default)
        {
            if (Factor is null || Factor.Id != factorId || Factor.LastUsedStep >= timeStep)
            {
                return Task.FromResult(false);
            }

            Factor = Factor with { LastUsedStep = timeStep };
            return Task.FromResult(true);
        }

        public Task<bool> RemoveTotpAsync(Guid accountId, CancellationToken cancellationToken = default)
        {
            var removed = Factor?.AccountId == accountId;
            Factor = removed ? null : Factor;
            return Task.FromResult(removed);
        }
    }
}
