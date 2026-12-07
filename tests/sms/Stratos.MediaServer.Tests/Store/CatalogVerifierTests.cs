// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Text.Json;
using NSec.Cryptography;
using Stratos.Core.Store;
using Stratos.MediaServer.Store;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Store;

namespace Stratos.MediaServer.Tests.Store;

/// <summary>
/// Tests the signed catalog (ORB-01) with real Ed25519 keys: a catalog is read only when a trusted key signed exactly
/// these bytes, and only while it is valid. A key change works with two signatures.
/// </summary>
public sealed class CatalogVerifierTests : IDisposable
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
    private readonly Key _old = NewKey();
    private readonly Key _new = NewKey();
    private readonly Key _stranger = NewKey();
    private readonly CatalogVerifier _verifier = new(new Ed25519SignatureVerifier(), new ManualTimeProvider(_now));

    /// <inheritdoc/>
    public void Dispose()
    {
        _old.Dispose();
        _new.Dispose();
        _stranger.Dispose();
    }

    /// <summary>Verifies that a catalog signed by a trusted key is read with every entry.</summary>
    [Fact]
    public void Verify_SignedByTrustedKey_ReturnsTheIndex()
    {
        // Arrange
        var catalog = Sign(Payload(Index()), _old);

        // Act
        var verified = _verifier.Verify(catalog, [Trusted(_old)]);

        // Assert
        verified.IsSuccess.Should().BeTrue();
        verified.Value.Packages.Should().ContainSingle().Which.Id.Should().Be("acme_subtitles");
    }

    /// <summary>
    /// Verifies the <c>alg</c> field (PQ-04): <c>EdDSA</c> or no field (an older catalog) is accepted from a trusted key;
    /// any other algorithm under a trusted key is refused; under an unknown key it is ignored beside a good signature.
    /// </summary>
    /// <param name="alg">The algorithm named on the trusted key's signature.</param>
    /// <param name="accepted">Whether the catalog is accepted.</param>
    [Theory]
    [InlineData("EdDSA", true)]
    [InlineData(null, true)]
    [InlineData("ML-DSA-65", false)]
    [InlineData("eddsa", false)]
    public void Verify_SignatureAlgorithm_IsCheckedForTrustedKeys(string? alg, bool accepted)
    {
        // Arrange
        var signed = Sign(Payload(Index()), _old);
        var stranger = Sign(Payload(Index()), _stranger).Signatures[0] with { Alg = "ML-DSA-65" };
        var catalog = signed with { Signatures = [signed.Signatures[0] with { Alg = alg }, stranger] };

        // Act
        var verified = _verifier.Verify(catalog, [Trusted(_old)]);

        // Assert
        verified.IsSuccess.Should().Be(accepted);
    }

    /// <summary>Verifies that any change to the signed bytes, or a key the server does not trust, is refused.</summary>
    /// <param name="scenario">What was done to the catalog.</param>
    [Theory]
    [InlineData("payloadChanged")]
    [InlineData("untrustedKey")]
    [InlineData("noSignature")]
    [InlineData("signatureTruncated")]
    [InlineData("trustedKeyFailsBesideAGoodOne")]
    [InlineData("payloadNotBase64")]
    public void Verify_Tampered_IsRefused(string scenario)
    {
        // Arrange
        var payload = Payload(Index());
        var good = Sign(payload, _old);
        var catalog = scenario switch
        {
            "payloadChanged" => good with { Payload = Base64Url.EncodeToString(Payload(Index(sha256: new string('b', 64)))) },
            "untrustedKey" => Sign(payload, _stranger),
            "noSignature" => good with { Signatures = [] },
            "signatureTruncated" => good with { Signatures = [good.Signatures[0] with { Signature = good.Signatures[0].Signature[..20] }] },
            "trustedKeyFailsBesideAGoodOne" => good with { Signatures = [good.Signatures[0], new(CatalogKey.IdOf(_new.PublicKey.Export(KeyBlobFormat.RawPublicKey)), good.Signatures[0].Signature)] },
            _ => good with { Payload = "not base64url!" },
        };

        // Act
        var verified = _verifier.Verify(catalog, [Trusted(_old), Trusted(_new)]);

        // Assert
        verified.Error.Should().Be(StoreErrors.CatalogSignatureInvalid);
    }

    /// <summary>
    /// Verifies the key change: during the overlap the store signs with both keys, so servers that trust only the old
    /// key and servers that already trust only the new one both accept it.
    /// </summary>
    [Fact]
    public void Verify_KeyChangeWithTwoSignatures_AcceptedByOldAndNewServers()
    {
        // Arrange
        var payload = Payload(Index());
        var both = new SignedCatalogDto(Base64Url.EncodeToString(payload), [.. Sign(payload, _old).Signatures, .. Sign(payload, _new).Signatures]);

        // Act
        var oldServer = _verifier.Verify(both, [Trusted(_old)]);
        var newServer = _verifier.Verify(both, [Trusted(_new)]);
        var neither = _verifier.Verify(both, [Trusted(_stranger)]);

        // Assert
        oldServer.IsSuccess.Should().BeTrue();
        newServer.IsSuccess.Should().BeTrue();
        neither.Error.Should().Be(StoreErrors.CatalogSignatureInvalid);
    }

    /// <summary>Verifies that an expired catalog, or one dated in the future, is refused even when its signature holds.</summary>
    /// <param name="generatedHours">When it was generated, in hours from now.</param>
    /// <param name="expiresHours">When it expires, in hours from now.</param>
    [Theory]
    [InlineData(-48, -1)]
    [InlineData(2, 48)]
    public void Verify_OutsideItsValidity_IsExpired(int generatedHours, int expiresHours)
    {
        // Arrange
        var index = Index() with { GeneratedAt = _now.AddHours(generatedHours), ExpiresAt = _now.AddHours(expiresHours) };

        // Act
        var verified = _verifier.Verify(Sign(Payload(index), _old), [Trusted(_old)]);

        // Assert
        verified.Error.Should().Be(StoreErrors.CatalogExpired);
    }

    /// <summary>Verifies that a signed catalog whose entries break the format is refused.</summary>
    /// <param name="scenario">What is wrong.</param>
    [Theory]
    [InlineData("badSha")]
    [InlineData("plainHttpUrl")]
    [InlineData("urlLeavesTheStore")]
    [InlineData("badId")]
    [InlineData("duplicate")]
    [InlineData("formatVersion")]
    [InlineData("validTooLong")]
    [InlineData("archiveTooLarge")]
    [InlineData("nameWithBidiOverride")]
    public void Verify_InvalidContent_IsRefused(string scenario)
    {
        // Arrange
        var entry = Index().Packages[0];
        var index = scenario switch
        {
            "badSha" => Index(sha256: "XYZ"),
            "plainHttpUrl" => Index() with { Packages = [entry with { Url = "http://store.example.test/p.zip" }] },
            "urlLeavesTheStore" => Index() with { Packages = [entry with { Url = "../other/p.zip" }] },
            "badId" => Index() with { Packages = [entry with { Id = "Acme Subtitles" }] },
            "duplicate" => Index() with { Packages = [entry, entry] },
            "formatVersion" => Index() with { FormatVersion = 2 },
            "validTooLong" => Index() with { ExpiresAt = _now.AddDays(365) },
            "archiveTooLarge" => Index() with { Packages = [entry with { Size = CatalogVerifier.MaxArchiveBytes + 1 }] },
            _ => Index() with { Packages = [entry with { Name = "Acme \u202Esubtitles" }] },
        };

        // Act
        var verified = _verifier.Verify(Sign(Payload(index), _old), [Trusted(_old)]);

        // Assert
        verified.Error.Should().Be(StoreErrors.CatalogInvalid);
    }

    /// <summary>
    /// Verifies that a key past its end date is no longer trusted, so a leaked official key stops working on servers
    /// that were never updated; and that a signature over the bare payload (without the catalog context) does not count.
    /// </summary>
    [Fact]
    public void Verify_KeyPastItsEndOrNoContext_IsRefused()
    {
        // Arrange
        var payload = Payload(Index());
        var ended = new CatalogKey(_old.PublicKey.Export(KeyBlobFormat.RawPublicKey), _now.AddMinutes(-1));
        var bare = new SignedCatalogDto(
            Base64Url.EncodeToString(payload),
            [new CatalogSignatureDto(Trusted(_old).KeyId, Base64Url.EncodeToString(SignatureAlgorithm.Ed25519.Sign(_old, payload)))]);

        // Act
        var afterEnd = _verifier.Verify(Sign(payload, _old), [ended]);
        var withoutContext = _verifier.Verify(bare, [Trusted(_old)]);

        // Assert
        afterEnd.Error.Should().Be(StoreErrors.CatalogSignatureInvalid);
        withoutContext.Error.Should().Be(StoreErrors.CatalogSignatureInvalid);
    }

    /// <summary>Verifies that, while the owner has not pinned the official key, no official catalog is trusted at all.</summary>
    [Fact]
    public void Verify_OfficialKeysNotPinnedYet_TrustsNothing()
    {
        // Act
        var verified = _verifier.Verify(Sign(Payload(Index()), _old), OfficialCatalogKeys.Pinned);

        // Assert
        OfficialCatalogKeys.Pinned.Should().BeEmpty("the owner adds the key; never a key whose private half is in the repository");
        verified.Error.Should().Be(StoreErrors.CatalogSignatureInvalid);
    }

    private static Key NewKey() => Key.Create(SignatureAlgorithm.Ed25519);

    private static CatalogKey Trusted(Key key) => new(key.PublicKey.Export(KeyBlobFormat.RawPublicKey));

    private static CatalogIndexDto Index(string? sha256 = null) => new(
        1,
        _now.AddHours(-1),
        _now.AddDays(7),
        [new CatalogEntryDto("acme_subtitles", PackageKind.Plugin, "Acme subtitles", "2.1.0", "1.0.0", "packages/acme_subtitles-2.1.0.zip", 1234, sha256 ?? new string('a', 64))]);

    private static byte[] Payload(CatalogIndexDto index) => JsonSerializer.SerializeToUtf8Bytes(index, StratosJson.Options);

    private static SignedCatalogDto Sign(byte[] payload, Key key) => new(
        Base64Url.EncodeToString(payload),
        [new CatalogSignatureDto(CatalogKey.IdOf(key.PublicKey.Export(KeyBlobFormat.RawPublicKey)), Base64Url.EncodeToString(SignatureAlgorithm.Ed25519.Sign(key, CatalogVerifier.SignedBytes(payload))))]);
}
