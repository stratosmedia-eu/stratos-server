// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using NSec.Cryptography;
using Stratos.Relay.Protocol.Authority;

namespace Stratos.Relay.Protocol.Tests.Authority;

/// <summary>Tests the server certificate format and its offline check (SMRS-03.2, section 13.2).</summary>
public sealed class RelayCertificateTests : IDisposable
{
    private readonly Key _authority = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Key _server = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly ManualTimeProvider _time = new();
    private readonly Guid _serverId = Guid.CreateVersion7();

    /// <inheritdoc/>
    public void Dispose()
    {
        _authority.Dispose();
        _server.Dispose();
    }

    private byte[] ServerKey => _server.PublicKey.Export(KeyBlobFormat.RawPublicKey);

    private long NowMs => _time.GetUtcNow().ToUnixTimeMilliseconds();

    private RelayAuthorityKeys Trust(Key? key = null) => new([(key ?? _authority).PublicKey.Export(KeyBlobFormat.RawPublicKey)]);

    private RelayCertificate Issue(long? notBefore = null, long? notAfter = null, Key? authority = null, Guid? serverId = null) =>
        RelayCertificate.Issue(authority ?? _authority, RandomNumberGenerator.GetBytes(16), serverId ?? _serverId, ServerKey,
            notBefore ?? NowMs, notAfter ?? NowMs + (long)TimeSpan.FromDays(365).TotalMilliseconds);

    private RelayCertificateCheck Check(RelayCertificate certificate, RelayRevocationList? revocations = null, RelayAuthorityKeys? trust = null, byte[]? key = null) =>
        new RelayCertificateValidator(trust ?? Trust(), _time).Check(certificate, _serverId, key ?? ServerKey, revocations);

    /// <summary>A certificate survives its text form unchanged, 236 characters, and checks as valid.</summary>
    [Fact]
    public void Encode_RoundTrip_KeepsEveryFieldAndIsValid()
    {
        // Arrange
        var certificate = Issue();

        // Act
        var text = certificate.Encode();
        var parsed = RelayCertificate.TryParse(text, out var read);

        // Assert
        text.Should().HaveLength(236);
        parsed.Should().BeTrue();
        read!.Encode().Should().Be(text);
        read.ServerId.Should().Be(_serverId);
        read.ServerKey.ToArray().Should().Equal(ServerKey);
        Check(read).Should().Be(RelayCertificateCheck.Valid);
    }

    /// <summary>Changing any byte of the signed part, or the signature, makes the certificate untrusted or out of form.</summary>
    [Fact]
    public void Check_AnyByteChanged_IsNotValid()
    {
        // Arrange
        var bytes = Base64UrlDecode(Issue().Encode());

        for (var i = 1; i < bytes.Length; i++)
        {
            // Act
            var changed = (byte[])bytes.Clone();
            changed[i] ^= 0x01;
            var parsed = RelayCertificate.TryParse(RelayEncoding.Encode(changed), out var certificate);

            // Assert: either refused by the form (period, zero ID) or by the check
            if (parsed)
            {
                Check(certificate!).Should().NotBe(RelayCertificateCheck.Valid, "byte {0} was changed", i);
            }
        }
    }

    /// <summary>A certificate from an authority the checker does not trust is untrusted.</summary>
    [Fact]
    public void Check_OtherAuthority_IsUntrusted()
    {
        using var other = Key.Create(SignatureAlgorithm.Ed25519);
        Check(Issue(authority: other)).Should().Be(RelayCertificateCheck.Untrusted);
    }

    /// <summary>A second trusted key (authority key rotation) is accepted too.</summary>
    [Fact]
    public void Check_SecondTrustedKey_IsValid()
    {
        using var next = Key.Create(SignatureAlgorithm.Ed25519);
        var trust = new RelayAuthorityKeys([_authority.PublicKey.Export(KeyBlobFormat.RawPublicKey), next.PublicKey.Export(KeyBlobFormat.RawPublicKey)]);
        Check(Issue(authority: next), trust: trust).Should().Be(RelayCertificateCheck.Valid);
    }

    /// <summary>A valid certificate presented with another key, or for another server ID, is refused.</summary>
    [Fact]
    public void Check_OtherKeyOrServer_IsWrongServer()
    {
        using var thief = Key.Create(SignatureAlgorithm.Ed25519);
        Check(Issue(), key: thief.PublicKey.Export(KeyBlobFormat.RawPublicKey)).Should().Be(RelayCertificateCheck.WrongServer);
        Check(Issue(serverId: Guid.CreateVersion7())).Should().Be(RelayCertificateCheck.WrongServer);
    }

    /// <summary>The validity period is enforced: expired at its end, not yet valid beyond the 5-minute clock tolerance.</summary>
    [Fact]
    public void Check_OutsidePeriod_IsExpiredOrNotYetValid()
    {
        var certificate = Issue(NowMs, NowMs + 60_000);
        _time.Advance(TimeSpan.FromMinutes(1));
        Check(certificate).Should().Be(RelayCertificateCheck.Expired);

        Check(Issue(NowMs + 4 * 60_000)).Should().Be(RelayCertificateCheck.Valid, "a clock 4 minutes behind is tolerated");
        Check(Issue(NowMs + 6 * 60_000)).Should().Be(RelayCertificateCheck.NotYetValid);
    }

    /// <summary>A certificate on the revocation list is revoked; others are not.</summary>
    [Fact]
    public void Check_OnRevocationList_IsRevoked()
    {
        // Arrange
        var revoked = Issue();
        var other = Issue();
        var list = RelayRevocationList.Sign(_authority, NowMs, NowMs + 3_600_000, [revoked.Serial]);
        RelayRevocationList.TryRead(list.ToJson(), Trust(), out var read).Should().BeTrue();

        // Act / Assert
        Check(revoked, read).Should().Be(RelayCertificateCheck.Revoked);
        Check(other, read).Should().Be(RelayCertificateCheck.Valid);
    }

    /// <summary>Text out of form is refused: wrong length, padding, another version, a period over 400 days.</summary>
    /// <param name="change">Which defect to build.</param>
    [Theory]
    [InlineData("short")]
    [InlineData("padded")]
    [InlineData("version")]
    [InlineData("period")]
    [InlineData("null")]
    public void TryParse_OutOfForm_IsRefused(string change)
    {
        var bytes = Base64UrlDecode(Issue().Encode());
        var text = change switch
        {
            "short" => RelayEncoding.Encode(bytes.AsSpan(0, bytes.Length - 1)),
            "padded" => RelayEncoding.Encode(bytes) + "=",
            "version" => RelayEncoding.Encode([2, .. bytes[1..]]),
            "period" => PeriodTooLong(bytes),
            _ => null,
        };

        RelayCertificate.TryParse(text, out _).Should().BeFalse();
    }

    /// <summary>The authority cannot issue a certificate with a validity over 400 days.</summary>
    [Fact]
    public void Issue_PeriodTooLong_Throws()
    {
        var act = () => Issue(NowMs, NowMs + (long)TimeSpan.FromDays(401).TotalMilliseconds);
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Random text never throws and is never a certificate.</summary>
    [Fact]
    public void TryParse_RandomText_NeverThrows()
    {
        var random = new Random(1234);
        for (var i = 0; i < 2000; i++)
        {
            var bytes = new byte[random.Next(0, 300)];
            random.NextBytes(bytes);
            var text = i % 2 == 0 ? RelayEncoding.Encode(bytes) : System.Text.Encoding.Latin1.GetString(bytes);
            if (RelayCertificate.TryParse(text, out var certificate))
            {
                Check(certificate).Should().NotBe(RelayCertificateCheck.Valid);
            }
        }
    }

    private static string PeriodTooLong(byte[] bytes)
    {
        var changed = (byte[])bytes.Clone();
        // notAfter starts after version (1), serial (16), server ID (16), key (32), notBefore (8).
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(changed.AsSpan(73), long.MaxValue);
        return RelayEncoding.Encode(changed);
    }

    private static byte[] Base64UrlDecode(string text) => System.Buffers.Text.Base64Url.DecodeFromChars(text);
}
