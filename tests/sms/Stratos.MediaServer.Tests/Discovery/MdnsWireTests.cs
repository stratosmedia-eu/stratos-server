// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Discovery;

namespace Stratos.MediaServer.Tests.Discovery;

/// <summary>Reading mDNS queries and writing responses, without a network.</summary>
public sealed class MdnsWireTests
{
    /// <summary>Verifies that the questions of a query are read with their type and the unicast-response bit.</summary>
    [Fact]
    public void TryReadQuery_TwoQuestions_ReadsBoth()
    {
        // Arrange
        var packet = DnsTestPackets.Query(7, ("_stratos._tcp.local", MdnsWire.TypePtr, false), ("Living room._stratos._tcp.local", MdnsWire.TypeSrv, true));

        // Act
        var ok = MdnsWire.TryReadQuery(packet, out var id, out var questions);

        // Assert
        ok.Should().BeTrue();
        id.Should().Be(7);
        questions.Should().HaveCount(2);
        questions[0].Name.Should().Be(DnsName.Parse("_STRATOS._tcp.local"));
        questions[0].WantsUnicast.Should().BeFalse();
        questions[1].Type.Should().Be(MdnsWire.TypeSrv);
        questions[1].WantsUnicast.Should().BeTrue();
    }

    /// <summary>Verifies that a compressed name (a pointer to an earlier name) is followed.</summary>
    [Fact]
    public void TryReadQuery_CompressedName_FollowsPointer()
    {
        // Arrange: the second question is "_unclaimed._sub" + a pointer to "_stratos._tcp.local" at offset 12.
        var first = DnsTestPackets.Query(0, ("_stratos._tcp.local", MdnsWire.TypePtr, false));
        byte[] second = [10, .. "_unclaimed"u8, 4, .. "_sub"u8, 0xC0, 12, 0, (byte)MdnsWire.TypePtr, 0, 1];
        byte[] packet = [.. first, .. second];
        packet[5] = 2;

        // Act
        var ok = MdnsWire.TryReadQuery(packet, out _, out var questions);

        // Assert
        ok.Should().BeTrue();
        questions[1].Name.ToString().Should().Be("_unclaimed._sub._stratos._tcp.local");
    }

    /// <summary>Verifies that responses, truncated packets and pointer loops are refused.</summary>
    /// <param name="hex">The packet, in hexadecimal.</param>
    [Theory]
    [InlineData("0000840000010000000000000000")]
    [InlineData("000000000001")]
    [InlineData("00000000000100000000000008_stratos")]
    [InlineData("000000000001000000000000C00C000C0001")]
    public void TryReadQuery_InvalidPacket_ReturnsFalse(string hex)
    {
        // Arrange
        var packet = hex.Contains('_', StringComparison.Ordinal)
            ? [.. Convert.FromHexString(hex[..^8]), .. "_stratos"u8.ToArray()]
            : Convert.FromHexString(hex);

        // Act
        var ok = MdnsWire.TryReadQuery(packet, out _, out _);

        // Assert
        ok.Should().BeFalse();
    }

    /// <summary>Verifies that a legacy unicast reply repeats the query's ID and questions and marks itself authoritative.</summary>
    [Fact]
    public void WriteResponse_LegacyUnicast_EchoesIdAndQuestions()
    {
        // Arrange
        MdnsWire.TryReadQuery(DnsTestPackets.Query(4242, ("_stratos._tcp.local", MdnsWire.TypePtr, false)), out var id, out var questions);
        var answer = new MdnsRecord(DnsName.Parse("_stratos._tcp.local"), MdnsWire.TypePtr, false, 4500, MdnsWire.PtrData(DnsName.Parse("_stratos._tcp.local").Prepend("A.B")));

        // Act
        var packet = MdnsWire.WriteResponse([answer], [], id, questions);
        var read = DnsTestPackets.ReadResponse(packet);

        // Assert
        read.Id.Should().Be(4242);
        read.Flags.Should().Be(0x8400);
        read.Questions.Should().Be(1);
        var record = read.Records.Should().ContainSingle().Which;
        record.Ttl.Should().Be(4500u);
        var offset = record.DataOffset;
        DnsTestPackets.ReadName(packet, ref offset).Should().Be("A.B._stratos._tcp.local");
    }
}
