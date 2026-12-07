// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Net;
using System.Text;
using Stratos.MediaServer.Discovery;

namespace Stratos.MediaServer.Tests.Discovery;

/// <summary>What the server announces before and after it is claimed (SSM-02.4, D-16), without a network.</summary>
public sealed class StratosAdvertisementTests
{
    private static readonly Guid _serverId = Guid.Parse("019273a4-9b2c-789a-bcde-0123456789ab");

    /// <summary>Verifies that an unclaimed server answers a browse with PTR, SRV (port), TXT (ID, version, claimed=0) and its address.</summary>
    [Fact]
    public void Answer_UnclaimedBrowse_ReturnsServiceWithSetupDetails()
    {
        // Arrange
        var advertisement = Create(claimed: false);

        // Act
        var records = Respond(advertisement, ("_stratos._tcp.local", MdnsWire.TypePtr));

        // Assert
        var srv = records.Single(record => record.Type == MdnsWire.TypeSrv);
        srv.Name.Should().Be("Living room._stratos._tcp.local");
        BinaryPrimitives.ReadUInt16BigEndian(srv.Data.AsSpan(4)).Should().Be(8790);
        srv.CacheFlush.Should().BeTrue();
        DnsTestPackets.Txt(records.Single(record => record.Type == MdnsWire.TypeTxt).Data)
            .Should().Equal("txtvers=1", $"id={_serverId}", "ver=0.1.0", "claimed=0", "proto=http");
        records.Single(record => record.Type == MdnsWire.TypeA).Data.Should().Equal(192, 168, 1, 5);
        records.Single(record => record.Type == MdnsWire.TypePtr).CacheFlush.Should().BeFalse();
    }

    /// <summary>Verifies that a claimed server announces only its name and port: no ID, no version, no setup subtype.</summary>
    [Fact]
    public void All_Claimed_CarriesOnlyNameAndPort()
    {
        // Arrange
        var advertisement = Create(claimed: true);

        // Act
        var packet = MdnsWire.WriteResponse(advertisement.All(), []);
        var records = DnsTestPackets.ReadResponse(packet).Records;

        // Assert
        DnsTestPackets.Txt(records.Single(record => record.Type == MdnsWire.TypeTxt).Data).Should().Equal("txtvers=1");
        records.Should().NotContain(record => record.Name.StartsWith("_unclaimed", StringComparison.Ordinal));
        var text = Encoding.UTF8.GetString(packet);
        text.Should().NotContain(_serverId.ToString()).And.NotContain("0.1.0");
        Respond(advertisement, ("_unclaimed._sub._stratos._tcp.local", MdnsWire.TypePtr)).Should().BeEmpty();
    }

    /// <summary>Verifies that the setup subtype is answered while the server is unclaimed.</summary>
    [Fact]
    public void Answer_UnclaimedSubtype_Answered()
    {
        // Act
        var records = Respond(Create(claimed: false), ("_unclaimed._sub._stratos._tcp.local", MdnsWire.TypePtr));

        // Assert
        records.Should().Contain(record => record.Type == MdnsWire.TypePtr && record.Name == "_unclaimed._sub._stratos._tcp.local");
    }

    /// <summary>Verifies the goodbye: every record with TTL 0.</summary>
    [Fact]
    public void All_Goodbye_EveryTtlZero()
    {
        // Act
        var records = DnsTestPackets.ReadResponse(MdnsWire.WriteResponse(Create(claimed: false).All(goodbye: true), [])).Records;

        // Assert
        records.Should().HaveCountGreaterThan(4).And.OnlyContain(record => record.Ttl == 0);
    }

    /// <summary>Verifies that questions about other services get no answer, and the instance and host are answered directly.</summary>
    [Fact]
    public void Answer_OtherQuestions_OnlyOwnNamesAnswered()
    {
        // Arrange
        var advertisement = Create(claimed: true);

        // Act
        var other = Respond(advertisement, ("_googlecast._tcp.local", MdnsWire.TypePtr));
        var instance = Respond(advertisement, ("Living room._stratos._tcp.local", MdnsWire.TypeAny));
        var meta = Respond(advertisement, ("_services._dns-sd._udp.local", MdnsWire.TypePtr));

        // Assert
        other.Should().BeEmpty();
        instance.Select(record => record.Type).Should().Contain([MdnsWire.TypeSrv, MdnsWire.TypeTxt, MdnsWire.TypeA]);
        meta.Should().ContainSingle();
    }

    /// <summary>Verifies that a long name with dots stays one label of at most 63 bytes, and an empty one becomes "Stratos".</summary>
    /// <param name="name">The server's name.</param>
    /// <param name="label">The instance label expected.</param>
    [Theory]
    [InlineData("Media.server v2", "Media.server v2")]
    [InlineData("   ", "Stratos")]
    [InlineData("Ćevapčići i ražnjići u Šibeniku, Splitu, Zadru i Dubrovniku zauvijek", "Ćevapčići i ražnjići u Šibeniku, Splitu, Zadru i Dubrovni")]
    public void Constructor_ServerName_FitsOneLabel(string name, string label)
    {
        // Act
        var advertisement = new StratosAdvertisement(_serverId, name, "0.1.0", 8790, [], claimed: true);

        // Assert
        advertisement.Instance.Labels[0].Should().Be(label);
        Encoding.UTF8.GetByteCount(advertisement.Instance.Labels[0]).Should().BeLessThanOrEqualTo(63);
        advertisement.Instance.Labels.Should().HaveCount(4);
    }

    private static StratosAdvertisement Create(bool claimed) =>
        new(_serverId, "Living room", "0.1.0", 8790, [IPAddress.Parse("192.168.1.5")], claimed);

    private static IReadOnlyList<ReadRecord> Respond(StratosAdvertisement advertisement, params (string Name, ushort Type)[] questions)
    {
        MdnsWire.TryReadQuery(DnsTestPackets.Query(0, [.. questions.Select(each => (each.Name, each.Type, false))]), out _, out var read);
        var (answers, additional) = advertisement.Answer(read);
        return answers.Count == 0 ? [] : DnsTestPackets.ReadResponse(MdnsWire.WriteResponse(answers, additional)).Records;
    }
}
