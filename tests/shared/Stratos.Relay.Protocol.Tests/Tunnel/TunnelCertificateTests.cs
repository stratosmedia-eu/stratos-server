// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NSec.Cryptography;
using Stratos.Relay.Protocol.Tunnel;

namespace Stratos.Relay.Protocol.Tests.Tunnel;

/// <summary>Tests the identity-bound tunnel certificates (TUNNEL.md sections 4.2 to 4.4, job P3).</summary>
public sealed class TunnelCertificateTests : IDisposable
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_793_450_000);
    private readonly Key _identity = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Key _other = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Guid _serverId = Guid.CreateVersion7();

    /// <inheritdoc/>
    public void Dispose()
    {
        _identity.Dispose();
        _other.Dispose();
    }

    private byte[] IdentityKey => _identity.PublicKey.Export(KeyBlobFormat.RawPublicKey);

    /// <summary>
    /// The transcript test vector: the layout of TUNNEL.md 4.2 for fixed inputs, built independently (length-prefixed fields,
    /// big-endian), so another implementation can check itself against it.
    /// </summary>
    [Fact]
    public void BuildTranscript_FixedInputs_MatchesTheVector()
    {
        // Arrange
        var serverId = Guid.Parse("019a3b4c-5d6e-7f80-9a1b-2c3d4e5f6a7b");
        var hash = Enumerable.Range(0, 32).Select(each => (byte)each).ToArray();

        // Act
        var transcript = TunnelCertificate.BuildTranscript(TunnelCertificateRole.Server, serverId, hash, 1_793_450_000, 1_793_622_800);

        // Assert
        Convert.ToHexStringLower(transcript).Should().Be(
            "0000001d73747261746f732d74756e6e656c2d7365727665722d636572742d7631"
            + "00000010019a3b4c5d6e7f809a1b2c3d4e5f6a7b"
            + "00000020000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f"
            + "00000008000000006ae5e010"
            + "00000008000000006ae88310");
    }

    /// <summary>Verifies the device label differs from the server's, so a device endorsement never passes as a server's.</summary>
    [Fact]
    public void BuildTranscript_DeviceRole_UsesTheDeviceLabel()
    {
        // Act
        var transcript = TunnelCertificate.BuildTranscript(TunnelCertificateRole.Device, _serverId, new byte[32], 1, 2);

        // Assert
        System.Text.Encoding.ASCII.GetString(transcript, 4, 29).Should().Be(TunnelCertificate.DeviceLabel);
    }

    /// <summary>Verifies a fresh certificate: P-256 with its private key, the subject, the times, and every check passes.</summary>
    [Fact]
    public void Create_ThenCheckWithThePinnedKey_Passes()
    {
        // Act
        using var certificate = Create(TunnelCertificateRole.Server, Now, Now.AddHours(48));
        var error = TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Server, _serverId, IdentityKey, Now.AddHours(1));

        // Assert
        error.Should().Be(TunnelCertificateError.None);
        certificate.HasPrivateKey.Should().BeTrue();
        certificate.Subject.Should().Be(TunnelCertificate.SubjectName);
        certificate.SerialNumberBytes.Length.Should().Be(16);
        using var key = certificate.GetECDsaPublicKey();
        key!.KeySize.Should().Be(256);
        certificate.Extensions[TunnelCertificate.ExtensionOid]!.Critical.Should().BeFalse();
    }

    /// <summary>Verifies the list check returns the endorsing key, and refuses a key not on the list.</summary>
    [Fact]
    public void Check_AllowedList_ReturnsTheKeyOrRefuses()
    {
        // Arrange
        using var certificate = Create(TunnelCertificateRole.Device, Now, Now.AddHours(1));
        var identityKey = IdentityKey;

        // Act
        var allowed = TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Device, _serverId, key => key.AsSpan().SequenceEqual(identityKey), Now, out var endorsing);
        var refused = TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Device, _serverId, _ => false, Now, out var none);

        // Assert
        allowed.Should().Be(TunnelCertificateError.None);
        endorsing.Should().Equal(identityKey);
        refused.Should().Be(TunnelCertificateError.UnknownKey);
        none.Should().BeNull();
    }

    /// <summary>Verifies a certificate endorsed by another key than the pinned one is refused.</summary>
    [Fact]
    public void Check_OtherPinnedKey_UnknownKey()
    {
        // Arrange
        using var certificate = Create(TunnelCertificateRole.Server, Now, Now.AddHours(1));

        // Act
        var error = TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Server, _serverId, _other.PublicKey.Export(KeyBlobFormat.RawPublicKey), Now);

        // Assert
        error.Should().Be(TunnelCertificateError.UnknownKey);
    }

    /// <summary>Verifies a certificate made for another server is refused.</summary>
    [Fact]
    public void Check_OtherServerId_WrongServer()
    {
        // Arrange
        using var certificate = Create(TunnelCertificateRole.Server, Now, Now.AddHours(1));

        // Act
        var error = TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Server, Guid.CreateVersion7(), IdentityKey, Now);

        // Assert
        error.Should().Be(TunnelCertificateError.WrongServer);
    }

    /// <summary>Verifies the role separation: a device's certificate does not pass as the server's, even with the same key.</summary>
    [Fact]
    public void Check_DeviceCertificateAsServer_BadSignature()
    {
        // Arrange
        using var certificate = Create(TunnelCertificateRole.Device, Now, Now.AddHours(1));

        // Act
        var error = TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Server, _serverId, IdentityKey, Now);

        // Assert
        error.Should().Be(TunnelCertificateError.BadSignature);
    }

    /// <summary>Verifies an endorsement copied onto a certificate with another P-256 key fails: the signature covers the key.</summary>
    [Fact]
    public void Check_EndorsementOnAnotherKey_BadSignature()
    {
        // Arrange
        using var original = Create(TunnelCertificateRole.Server, Now, Now.AddHours(1));
        var endorsement = original.Extensions[TunnelCertificate.ExtensionOid]!.RawData;
        using var forged = Build(endorsement, Now, Now.AddHours(1));

        // Act
        var error = TunnelCertificate.Check(forged, null, TunnelCertificateRole.Server, _serverId, IdentityKey, Now);

        // Assert
        error.Should().Be(TunnelCertificateError.BadSignature);
    }

    /// <summary>Verifies the time check: before (beyond the skew), after, and within the five minutes of skew.</summary>
    /// <param name="offsetSeconds">The check's time, relative to the certificate's start.</param>
    /// <param name="expected">Whether the certificate passes.</param>
    [Theory]
    [InlineData(-301, false)]
    [InlineData(-299, true)]
    [InlineData(3600 + 299, true)]
    [InlineData(3600 + 301, false)]
    public void Check_ClockAgainstValidity_HonoursTheSkew(int offsetSeconds, bool expected)
    {
        // Arrange
        using var certificate = Create(TunnelCertificateRole.Server, Now, Now.AddHours(1));

        // Act
        var error = TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Server, _serverId, IdentityKey, Now.AddSeconds(offsetSeconds));

        // Assert
        error.Should().Be(expected ? TunnelCertificateError.None : TunnelCertificateError.WrongTime);
    }

    /// <summary>Verifies an endorsement longer than seven days is refused, even when correctly signed.</summary>
    [Fact]
    public void Check_EndorsedForEightDays_WrongTime()
    {
        // Arrange
        var notAfter = Now.AddDays(8);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var transcript = TunnelCertificate.BuildTranscript(TunnelCertificateRole.Server, _serverId, SHA256.HashData(key.ExportSubjectPublicKeyInfo()), Now.ToUnixTimeSeconds(), notAfter.ToUnixTimeSeconds());
        var value = Endorsement(IdentityKey, _serverId, Now, notAfter, SignatureAlgorithm.Ed25519.Sign(_identity, transcript));
        using var certificate = Build(value, Now, notAfter, key);

        // Act
        var error = TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Server, _serverId, IdentityKey, Now);

        // Assert
        error.Should().Be(TunnelCertificateError.WrongTime);
    }

    /// <summary>Verifies the certificate's own times must equal the endorsed ones.</summary>
    [Fact]
    public void Check_CertificateTimesDifferFromEndorsement_WrongTime()
    {
        // Arrange
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var transcript = TunnelCertificate.BuildTranscript(TunnelCertificateRole.Server, _serverId, SHA256.HashData(key.ExportSubjectPublicKeyInfo()), Now.ToUnixTimeSeconds(), Now.AddHours(1).ToUnixTimeSeconds());
        var value = Endorsement(IdentityKey, _serverId, Now, Now.AddHours(1), SignatureAlgorithm.Ed25519.Sign(_identity, transcript));
        using var certificate = Build(value, Now, Now.AddDays(3), key);

        // Act
        var error = TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Server, _serverId, IdentityKey, Now);

        // Assert
        error.Should().Be(TunnelCertificateError.WrongTime);
    }

    /// <summary>Verifies a certificate without the extension, or with a malformed one, is refused (.NET cannot build one with it twice).</summary>
    [Fact]
    public void Check_MissingOrMalformedExtension_NoEndorsement()
    {
        // Arrange
        using var good = Create(TunnelCertificateRole.Server, Now, Now.AddHours(1));
        var wrongFormat = (byte[])good.Extensions[TunnelCertificate.ExtensionOid]!.RawData.Clone();
        wrongFormat[3] = 0x02;
        using var none = Build(null, Now, Now.AddHours(1));
        using var malformed = Build(wrongFormat, Now, Now.AddHours(1));

        // Act
        TunnelCertificateError Check(X509Certificate2 certificate) =>
            TunnelCertificate.Check(certificate, null, TunnelCertificateRole.Server, _serverId, IdentityKey, Now);

        // Assert
        Check(none).Should().Be(TunnelCertificateError.NoEndorsement);
        Check(malformed).Should().Be(TunnelCertificateError.NoEndorsement);
    }

    /// <summary>Verifies check 1: no certificate, an RSA key, a P-384 key, or extra certificates in the chain are refused.</summary>
    [Fact]
    public void Check_NoCertificateWrongKeyOrExtraCertificates_WrongKey()
    {
        // Arrange
        using var good = Create(TunnelCertificateRole.Server, Now, Now.AddHours(1));
        using var rsa = RSA.Create(2048);
        using var rsaCertificate = new CertificateRequest(TunnelCertificate.SubjectName, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(Now, Now.AddHours(1));
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        using var p384Certificate = new CertificateRequest(TunnelCertificate.SubjectName, p384, HashAlgorithmName.SHA256).CreateSelfSigned(Now, Now.AddHours(1));
        using var chain = new X509Chain();
        chain.ChainPolicy.ExtraStore.Add(rsaCertificate);

        // Act
        TunnelCertificateError Check(X509Certificate2? certificate, X509Chain? with = null) =>
            TunnelCertificate.Check(certificate, with, TunnelCertificateRole.Server, _serverId, IdentityKey, Now);

        // Assert
        Check(null).Should().Be(TunnelCertificateError.WrongKey);
        Check(rsaCertificate).Should().Be(TunnelCertificateError.WrongKey);
        Check(p384Certificate).Should().Be(TunnelCertificateError.WrongKey);
        Check(good, chain).Should().Be(TunnelCertificateError.WrongKey);
    }

    /// <summary>Verifies the guards of <see cref="TunnelCertificate.Create(TunnelCertificateRole, Key, Guid, DateTimeOffset, DateTimeOffset)"/>.</summary>
    [Fact]
    public void Create_EmptyOrTooLongValidityOrBadSigner_Throws()
    {
        // Act
        var empty = () => Create(TunnelCertificateRole.Server, Now, Now);
        var tooLong = () => Create(TunnelCertificateRole.Server, Now, Now.AddDays(7).AddSeconds(1));
        var badSigner = () => TunnelCertificate.Create(TunnelCertificateRole.Server, IdentityKey, _ => new byte[10], _serverId, Now, Now.AddHours(1));

        // Assert
        empty.Should().Throw<ArgumentException>();
        tooLong.Should().Throw<ArgumentException>();
        badSigner.Should().Throw<ArgumentException>();
    }

    private X509Certificate2 Create(TunnelCertificateRole role, DateTimeOffset notBefore, DateTimeOffset notAfter) =>
        TunnelCertificate.Create(role, _identity, _serverId, notBefore, notAfter);

    /// <summary>The extension value: DER OCTET STRING header, then the 129 bytes of TUNNEL.md 4.2.</summary>
    private static byte[] Endorsement(byte[] identityKey, Guid serverId, DateTimeOffset notBefore, DateTimeOffset notAfter, byte[] signature)
    {
        var value = new byte[3 + TunnelCertificate.EndorsementBytes];
        value[0] = 0x04;
        value[1] = 0x81;
        value[2] = TunnelCertificate.EndorsementBytes;
        value[3] = 0x01;
        identityKey.CopyTo(value, 4);
        serverId.TryWriteBytes(value.AsSpan(36, 16), bigEndian: true, out _);
        BinaryPrimitives.WriteInt64BigEndian(value.AsSpan(52), notBefore.ToUnixTimeSeconds());
        BinaryPrimitives.WriteInt64BigEndian(value.AsSpan(60), notAfter.ToUnixTimeSeconds());
        signature.CopyTo(value, 68);
        return value;
    }

    private static X509Certificate2 Build(byte[]? extension, DateTimeOffset notBefore, DateTimeOffset notAfter, ECDsa? key = null)
    {
        using var own = key is null ? ECDsa.Create(ECCurve.NamedCurves.nistP256) : null;
        var request = new CertificateRequest(TunnelCertificate.SubjectName, key ?? own!, HashAlgorithmName.SHA256);
        if (extension is not null)
        {
            request.CertificateExtensions.Add(new X509Extension(TunnelCertificate.ExtensionOid, extension, critical: false));
        }

        return request.CreateSelfSigned(notBefore, notAfter);
    }
}
