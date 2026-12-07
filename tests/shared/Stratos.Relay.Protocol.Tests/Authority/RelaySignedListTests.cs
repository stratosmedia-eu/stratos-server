// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using NSec.Cryptography;
using Stratos.Relay.Protocol.Authority;

namespace Stratos.Relay.Protocol.Tests.Authority;

/// <summary>Tests the signed revocation list and federation allowlist (SMRS-03.2 to 03.4, sections 13.3 and 13.4).</summary>
public sealed class RelaySignedListTests : IDisposable
{
    private const long IssuedAt = 1_793_450_000_000;
    private const long ExpiresAt = IssuedAt + 86_400_000;
    private readonly Key _authority = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Key _relay = Key.Create(SignatureAlgorithm.Ed25519);

    /// <inheritdoc/>
    public void Dispose()
    {
        _authority.Dispose();
        _relay.Dispose();
    }

    private RelayAuthorityKeys Trust => new([_authority.PublicKey.Export(KeyBlobFormat.RawPublicKey)]);

    private byte[] RelayKey => _relay.PublicKey.Export(KeyBlobFormat.RawPublicKey);

    /// <summary>A signed revocation list reads back with every serial, in any input order, without duplicates.</summary>
    [Fact]
    public void RevocationList_RoundTrip_HoldsEverySerial()
    {
        // Arrange
        var serials = Enumerable.Range(0, 50).Select(_ => (ReadOnlyMemory<byte>)RandomNumberGenerator.GetBytes(16)).ToArray();

        // Act
        var list = RelayRevocationList.Sign(_authority, IssuedAt, ExpiresAt, [.. serials, serials[0]]);
        var read = RelayRevocationList.TryRead(list.ToJson(), Trust, out var verified);

        // Assert
        read.Should().BeTrue();
        verified!.Count.Should().Be(50);
        serials.Count(serial => verified.Contains(serial.Span)).Should().Be(50);
        verified.Contains(RandomNumberGenerator.GetBytes(16)).Should().BeFalse();
        verified.IssuedAtMs.Should().Be(IssuedAt);
    }

    /// <summary>A list from another authority, with a changed field, or out of canonical order is refused.</summary>
    /// <param name="change">Which defect to build.</param>
    [Theory]
    [InlineData("other-authority")]
    [InlineData("issued")]
    [InlineData("entry")]
    [InlineData("order")]
    [InlineData("version")]
    [InlineData("period")]
    public void RevocationList_Tampered_IsRefused(string change)
    {
        // Arrange
        using var other = Key.Create(SignatureAlgorithm.Ed25519);
        var serials = new[] { RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(16) }.Select(s => (ReadOnlyMemory<byte>)s);
        var list = RelayRevocationList.Sign(change == "other-authority" ? other : _authority, IssuedAt, ExpiresAt, serials);
        var document = list.Document;
        document = change switch
        {
            "issued" => document with { IssuedAtMs = IssuedAt + 1 },
            "entry" => document with { Revoked = [document.Revoked[0], RelayEncoding.Encode(RandomNumberGenerator.GetBytes(16))] },
            "order" => document with { Revoked = [document.Revoked[1], document.Revoked[0]] },
            "version" => document with { Version = 2 },
            "period" => document with { ExpiresAtMs = IssuedAt + (long)TimeSpan.FromDays(40).TotalMilliseconds },
            _ => document,
        };
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(document, AuthorityJsonContext.Default.RevocationListDocument);

        // Act / Assert
        RelayRevocationList.TryRead(json, Trust, out _).Should().BeFalse();
    }

    /// <summary>The allowlist admits a listed relay only with its own key; removal from a newer list is the revocation.</summary>
    [Fact]
    public void Allowlist_IsAdmitted_OnlyListedRelayWithItsKey()
    {
        // Arrange
        using var stranger = Key.Create(SignatureAlgorithm.Ed25519);
        var list = RelayFederationAllowlist.Sign(_authority, IssuedAt, ExpiresAt, [("eu-fra-1.relay.example.org", RelayKey), ("relay.example.net", stranger.PublicKey.Export(KeyBlobFormat.RawPublicKey))]);

        // Act
        RelayFederationAllowlist.TryRead(list.ToJson(), Trust, out var verified).Should().BeTrue();
        var removed = RelayFederationAllowlist.Sign(_authority, IssuedAt + 1, ExpiresAt, [("relay.example.net", stranger.PublicKey.Export(KeyBlobFormat.RawPublicKey))]);
        RelayFederationAllowlist.TryRead(removed.ToJson(), Trust, out var afterRemoval).Should().BeTrue();

        // Assert
        verified!.IsAdmitted("eu-fra-1.relay.example.org", RelayKey).Should().BeTrue();
        verified.IsAdmitted("eu-fra-1.relay.example.org", stranger.PublicKey.Export(KeyBlobFormat.RawPublicKey)).Should().BeFalse("a relay is admitted with its own key only");
        verified.IsAdmitted("other.example.org", RelayKey).Should().BeFalse();
        afterRemoval!.IsAdmitted("eu-fra-1.relay.example.org", RelayKey).Should().BeFalse();
    }

    /// <summary>An allowlist with a changed entry, a second entry for one relay, or a bad relay ID is refused.</summary>
    /// <param name="change">Which defect to build.</param>
    [Theory]
    [InlineData("key")]
    [InlineData("duplicate")]
    [InlineData("relay-id")]
    public void Allowlist_Tampered_IsRefused(string change)
    {
        var list = RelayFederationAllowlist.Sign(_authority, IssuedAt, ExpiresAt, [("a.example.org", RelayKey), ("b.example.org", RelayKey)]);
        var document = list.Document;
        var first = document.Relays[0];
        document = change switch
        {
            "key" => document with { Relays = [first with { Key = RelayEncoding.Encode(RandomNumberGenerator.GetBytes(32)) }, document.Relays[1]] },
            "duplicate" => document with { Relays = [first, first] },
            _ => document with { Relays = [first with { RelayId = "A.example.org" }, document.Relays[1]] },
        };
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(document, AuthorityJsonContext.Default.FederationAllowlistDocument);

        RelayFederationAllowlist.TryRead(json, Trust, out _).Should().BeFalse();
    }

    /// <summary>Random bytes, JSON of the wrong shape, duplicate properties and oversize documents never throw and are refused.</summary>
    [Fact]
    public void TryRead_HostileInput_NeverThrows()
    {
        var random = new Random(4321);
        List<byte[]> inputs =
        [
            Encoding.UTF8.GetBytes("{}"),
            Encoding.UTF8.GetBytes("[]"),
            Encoding.UTF8.GetBytes("{\"v\":1,\"v\":1}"),
            Encoding.UTF8.GetBytes("{\"v\":1,\"authorityKey\":null,\"issuedAtMs\":1,\"expiresAtMs\":2,\"revoked\":[],\"relays\":[],\"signature\":\"x\"}"),
            new byte[(4 * 1024 * 1024) + 1],
        ];
        for (var i = 0; i < 1000; i++)
        {
            var bytes = new byte[random.Next(0, 400)];
            random.NextBytes(bytes);
            inputs.Add(bytes);
        }

        foreach (var input in inputs)
        {
            RelayRevocationList.TryRead(input, Trust, out _).Should().BeFalse();
            RelayFederationAllowlist.TryRead(input, Trust, out _).Should().BeFalse();
        }
    }

    /// <summary>The trust set refuses no keys, too many, or a key out of form.</summary>
    [Fact]
    public void AuthorityKeys_Parse_RefusesBadLists()
    {
        var key = RelayEncoding.Encode(_authority.PublicKey.Export(KeyBlobFormat.RawPublicKey));
        ((Func<RelayAuthorityKeys>)(() => RelayAuthorityKeys.Parse(string.Empty))).Should().Throw<ArgumentException>();
        ((Func<RelayAuthorityKeys>)(() => RelayAuthorityKeys.Parse(key + "=,"))).Should().Throw<ArgumentException>();
        ((Func<RelayAuthorityKeys>)(() => RelayAuthorityKeys.Parse(string.Join(',', Enumerable.Repeat(key, 9))))).Should().Throw<ArgumentException>();
        RelayAuthorityKeys.Parse($" {key} , {key}").Should().NotBeNull();
    }

    /// <summary>The request transcripts carry their own labels and the authority ID, so no signature passes as another.</summary>
    [Fact]
    public void RequestTranscripts_AreSeparatedByLabelAndAuthority()
    {
        var serverId = Guid.CreateVersion7();
        var registration = AuthorityRequestSigner.RegistrationTranscript("ca.example.org", serverId, RelayKey, "a@example.org", IssuedAt);
        var other = AuthorityRequestSigner.RegistrationTranscript("ca.example.net", serverId, RelayKey, "a@example.org", IssuedAt);
        var renewal = AuthorityRequestSigner.RenewalTranscript("ca.example.org", new byte[16], serverId, RelayKey, IssuedAt);

        registration.Should().NotEqual(other);
        registration.AsSpan(4, AuthorityRequestSigner.RegistrationLabel.Length).ToArray().Should().Equal(Encoding.ASCII.GetBytes(AuthorityRequestSigner.RegistrationLabel));
        renewal.AsSpan(4, AuthorityRequestSigner.RenewalLabel.Length).ToArray().Should().Equal(Encoding.ASCII.GetBytes(AuthorityRequestSigner.RenewalLabel));
    }
}
