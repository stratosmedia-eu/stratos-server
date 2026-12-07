// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Net;
using System.Text;
using Stratos.Relay.Protocol.Stun;

namespace Stratos.Relay.Protocol.Tests.Stun;

/// <summary>Tests the STUN parser and encoder with the test vectors of RFC 5769 and with broken input.</summary>
public sealed class StunVectorTests
{
    /// <summary>RFC 5769 §2.1, sample request (SOFTWARE, PRIORITY, ICE-CONTROLLED, USERNAME, MESSAGE-INTEGRITY, FINGERPRINT).</summary>
    internal static readonly byte[] SampleRequest = Convert.FromHexString(
        "000100582112a442b7e7a701bc34d686fa87dfae" +
        "802200105354554e2074657374" + "20636c69656e74" +
        "002400046e0001ff" +
        "80290008932ff9b151263b36" +
        "000600096576746a3a68367659202020" +
        "000800149aeaa70cbfd8cb56781ef2b5b2d3f249c1b571a2" +
        "80280004e57a3bcf");

    /// <summary>RFC 5769 §2.2, sample IPv4 response: 192.0.2.1 port 32853.</summary>
    internal static readonly byte[] SampleIPv4Response = Convert.FromHexString(
        "0101003c2112a442b7e7a701bc34d686fa87dfae" +
        "8022000b7465737420766563746f7220" +
        "002000080001a147e112a643" +
        "000800142b91f599fd9e90c38c7489f92af9ba53f06be7d7" +
        "80280004c07d4c96");

    /// <summary>RFC 5769 §2.3, sample IPv6 response: 2001:db8:1234:5678:11:2233:4455:6677 port 32853.</summary>
    internal static readonly byte[] SampleIPv6Response = Convert.FromHexString(
        "010100482112a442b7e7a701bc34d686fa87dfae" +
        "8022000b7465737420766563746f7220" +
        "002000140002a1470113a9faa5d3f179bc25f4b5bed2b9d9" +
        "00080014a382954e4be67bf11784c97c8292c275bfe3ed41" +
        "80280004c8fb0b4c");

    private static readonly byte[] TransactionId = Convert.FromHexString("b7e7a701bc34d686fa87dfae");

    /// <summary>
    /// Verifies that the sample request parses with its FINGERPRINT checked and its attributes in order. The FINGERPRINT
    /// covers every byte before it, so a typo in the vectors above fails here and in the two response tests.
    /// </summary>
    [Fact]
    public void TryRead_SampleRequest_ParsesWithValidFingerprint()
    {
        // Act
        var ok = StunMessageReader.TryRead(SampleRequest, out var message);

        // Assert
        ok.Should().BeTrue();
        message!.Type.Should().Be(Protocol.Stun.Stun.BindingRequest);
        message.TransactionId.ToArray().Should().Equal(TransactionId);
        message.HasFingerprint.Should().BeTrue();
        message.Attributes.Select(attribute => attribute.Type).Should().Equal(
            Protocol.Stun.Stun.Software, Protocol.Stun.Stun.Priority, (ushort)0x8029, Protocol.Stun.Stun.Username,
            Protocol.Stun.Stun.MessageIntegrity, Protocol.Stun.Stun.Fingerprint);
        Encoding.UTF8.GetString(message.Attributes[3].Value.Span).Should().Be("evtj:h6vY");
    }

    /// <summary>Verifies that the sample responses give the RFC's mapped addresses for IPv4 and IPv6.</summary>
    /// <param name="name">Which vector.</param>
    /// <param name="expected">The address the RFC states.</param>
    [Theory]
    [InlineData("ipv4", "192.0.2.1")]
    [InlineData("ipv6", "2001:db8:1234:5678:11:2233:4455:6677")]
    public void TryGetMappedAddress_SampleResponse_GivesRfcAddress(string name, string expected)
    {
        // Act
        StunMessageReader.TryRead(Vector(name), out var message).Should().BeTrue();
        var ok = message!.TryGetMappedAddress(out var mapped);

        // Assert
        ok.Should().BeTrue();
        mapped.Should().Be(new IPEndPoint(IPAddress.Parse(expected), 32853));
    }

    /// <summary>Verifies that the encoder writes the same XOR-MAPPED-ADDRESS bytes as the RFC's responses.</summary>
    /// <param name="name">Which vector.</param>
    /// <param name="address">The mapped address.</param>
    [Theory]
    [InlineData("ipv4", "192.0.2.1")]
    [InlineData("ipv6", "2001:db8:1234:5678:11:2233:4455:6677")]
    public void WriteBindingSuccess_RfcAddress_WritesRfcAttributeBytes(string name, string address)
    {
        // Arrange
        var vector = Vector(name);
        var attributeLength = name == "ipv4" ? 12 : 24;
        var expected = vector.AsSpan(36, attributeLength).ToArray();

        // Act
        var response = StunMessageWriter.WriteBindingSuccess(TransactionId, new IPEndPoint(IPAddress.Parse(address), 32853), fingerprint: true);

        // Assert
        response.AsSpan(20, attributeLength).ToArray().Should().Equal(expected);
        StunMessageReader.TryRead(response, out var parsed).Should().BeTrue("the written FINGERPRINT must verify");
        parsed!.HasFingerprint.Should().BeTrue();
        parsed.Attributes.Should().NotContain(attribute => attribute.Type == Protocol.Stun.Stun.Software);
    }

    /// <summary>Verifies that a written Binding request parses back with its transaction ID and a valid FINGERPRINT.</summary>
    [Fact]
    public void WriteBindingRequest_RoundTrip_ParsesBack()
    {
        // Act
        var request = StunMessageWriter.WriteBindingRequest(TransactionId);

        // Assert
        request.Length.Should().Be(28);
        StunMessageReader.TryRead(request, out var parsed).Should().BeTrue();
        parsed!.Type.Should().Be(Protocol.Stun.Stun.BindingRequest);
        parsed.TransactionId.ToArray().Should().Equal(TransactionId);
        parsed.HasFingerprint.Should().BeTrue();
    }

    /// <summary>Verifies that one changed byte anywhere before the FINGERPRINT makes the message unreadable.</summary>
    [Fact]
    public void TryRead_AnyByteChanged_FingerprintRefuses()
    {
        for (var index = 20; index < SampleRequest.Length - 8; index++)
        {
            // Arrange
            var tampered = SampleRequest.ToArray();
            tampered[index] ^= 0x01;

            // Act + Assert
            StunMessageReader.TryRead(tampered, out _).Should().BeFalse($"byte {index} was changed");
        }
    }

    /// <summary>Verifies that malformed datagrams are refused.</summary>
    /// <param name="hex">The datagram.</param>
    [Theory]
    [InlineData("")]
    [InlineData("0001000021")]
    [InlineData("000100002112a443b7e7a701bc34d686fa87dfae")]
    [InlineData("c00100002112a442b7e7a701bc34d686fa87dfae")]
    [InlineData("000100042112a442b7e7a701bc34d686fa87dfae")]
    [InlineData("000100082112a442b7e7a701bc34d686fa87dfae0006000561626364")]
    [InlineData("000100022112a442b7e7a701bc34d686fa87dfae0000")]
    [InlineData("000100102112a442b7e7a701bc34d686fa87dfae80280004000000000006000000000000")]
    public void TryRead_Malformed_Refuses(string hex)
    {
        // Act + Assert
        StunMessageReader.TryRead(Convert.FromHexString(hex), out _).Should().BeFalse();
    }

    /// <summary>Verifies that a FINGERPRINT followed by another attribute is refused (it must be last).</summary>
    [Fact]
    public void TryRead_FingerprintNotLast_Refuses()
    {
        // Arrange: a valid request with a 4-byte attribute appended after its FINGERPRINT, length fixed up.
        var request = StunMessageWriter.WriteBindingRequest(TransactionId).Concat(new byte[] { 0x80, 0x29, 0x00, 0x00 }).ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(2), (ushort)(request.Length - 20));

        // Act + Assert
        StunMessageReader.TryRead(request, out _).Should().BeFalse();
    }

    /// <summary>Verifies that random datagrams never make the parser throw (fuzz).</summary>
    [Fact]
    public void TryRead_RandomBytes_NeverThrows()
    {
        var random = new Random(5769);
        for (var i = 0; i < 20_000; i++)
        {
            var datagram = new byte[random.Next(0, 200)];
            random.NextBytes(datagram);
            if (datagram.Length >= 8 && i % 2 == 0)
            {
                // Half with a valid cookie and length, so the attribute walk is reached.
                BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(2), (ushort)(datagram.Length - 20));
                BinaryPrimitives.WriteUInt32BigEndian(datagram.AsSpan(4), Protocol.Stun.Stun.MagicCookie);
                datagram[0] &= 0x3F;
            }

            var act = () => StunMessageReader.TryRead(datagram, out var message) && message.TryGetMappedAddress(out _);
            act.Should().NotThrow();
        }
    }

    private static byte[] Vector(string name) => name switch
    {
        "request" => SampleRequest.ToArray(),
        "ipv4" => SampleIPv4Response.ToArray(),
        _ => SampleIPv6Response.ToArray(),
    };
}
