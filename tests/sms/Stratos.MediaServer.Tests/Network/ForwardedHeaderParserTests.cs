// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Stratos.MediaServer.Network;

namespace Stratos.MediaServer.Tests.Network;

/// <summary>Tests <see cref="ForwardedHeaderParser"/>: the <c>X-Forwarded-*</c> headers and RFC 7239 <c>Forwarded</c>.</summary>
public sealed class ForwardedHeaderParserTests
{
    /// <summary>Verifies the node forms a proxy writes, and that anything else gives no address.</summary>
    /// <param name="node">The text of one <c>for</c> entry.</param>
    /// <param name="expected">The address, or <c>null</c> when the entry holds none.</param>
    [Theory]
    [InlineData("192.0.2.43", "192.0.2.43")]
    [InlineData("192.0.2.43:47011", "192.0.2.43")]
    [InlineData("\"192.0.2.43:47011\"", "192.0.2.43")]
    [InlineData("2001:db8:cafe::17", "2001:db8:cafe::17")]
    [InlineData("\"[2001:db8:cafe::17]:4711\"", "2001:db8:cafe::17")]
    [InlineData("[2001:db8:cafe::17]", "2001:db8:cafe::17")]
    [InlineData("unknown", null)]
    [InlineData("_hidden", null)]
    [InlineData("10.1", null)]
    [InlineData("[192.0.2.43]", null)]
    [InlineData("", null)]
    [InlineData("example.org", null)]
    public void ParseNode_Text_GivesTheAddress(string node, string? expected)
    {
        // Act
        var address = ForwardedHeaderParser.ParseNode(node);

        // Assert
        address.Should().Be(expected is null ? null : IPAddress.Parse(expected));
    }

    /// <summary>Verifies that every <c>X-Forwarded-For</c> line counts, in order, and that proto and host come from the last value.</summary>
    [Fact]
    public void FromXForwarded_SeveralValues_KeepsTheChainAndTakesTheNearestProtoAndHost()
    {
        // Arrange
        var headers = new HeaderDictionary
        {
            ["X-Forwarded-For"] = new(["203.0.113.9, 10.0.0.2", "10.0.0.3"]),
            ["X-Forwarded-Proto"] = "http, https",
            ["X-Forwarded-Host"] = "media.example.org",
        };

        // Act
        var values = ForwardedHeaderParser.FromXForwarded(headers);

        // Assert
        values.For.Should().Equal(IPAddress.Parse("203.0.113.9"), IPAddress.Parse("10.0.0.2"), IPAddress.Parse("10.0.0.3"));
        values.Proto.Should().Be("https");
        values.Host.Should().Be("media.example.org");
    }

    /// <summary>Verifies the RFC 7239 header: elements, pairs, quoted values, case-insensitive names, and the last element's proto and host.</summary>
    [Fact]
    public void FromForwarded_SeveralElements_ReadsEachElement()
    {
        // Arrange
        var headers = new HeaderDictionary
        {
            ["Forwarded"] = "for=unknown, For=\"[2001:db8::7]:4711\";proto=http, for=192.0.2.60;PROTO=https;host=\"media.example.org:443\";by=203.0.113.43",
        };

        // Act
        var values = ForwardedHeaderParser.FromForwarded(headers);

        // Assert
        values.For.Should().Equal(null, IPAddress.Parse("2001:db8::7"), IPAddress.Parse("192.0.2.60"));
        values.Proto.Should().Be("https");
        values.Host.Should().Be("media.example.org:443");
    }

    /// <summary>
    /// Verifies quoted pairs (SEC-R4, H2): a backslash takes the next character as it is, so an escaped quote neither ends
    /// a quoted value nor opens a new one, and commas and semicolons inside the value split nothing.
    /// </summary>
    [Fact]
    public void FromForwarded_QuotedPairs_AreReadAsTheirCharacter()
    {
        // Arrange
        var headers = new HeaderDictionary
        {
            ["Forwarded"] = "for=192.0.2.1;x=\"a\\\"b, c;d\\\\\", for=192.0.2.60;host=\"media.example.org\"",
        };

        // Act
        var values = ForwardedHeaderParser.FromForwarded(headers);

        // Assert
        values.For.Should().Equal(IPAddress.Parse("192.0.2.1"), IPAddress.Parse("192.0.2.60"));
        values.Host.Should().Be("media.example.org");
    }

    /// <summary>
    /// Verifies that a malformed line (SEC-R4, H2) with nothing readable after a comma is believed in no part: it counts as
    /// one hop without an address, and gives no proto or host. Each line is read on its own, so the line after a malformed
    /// one is read as usual.
    /// </summary>
    /// <param name="line">A malformed <c>Forwarded</c> line.</param>
    [Theory]
    [InlineData("for=192.0.2.1;host=evil.example;x=\"open")]
    [InlineData("for=192.0.2.1;x=\"ends with a backslash\\")]
    [InlineData("for=192.0.2.1;x=a\"b\"")]
    [InlineData("for=192.0.2.1;x=\"a\"b, x=\"c")]
    [InlineData("for=junk=\"192.0.2.1\"")]
    public void FromForwarded_MalformedLine_GivesOneHopWithoutAnAddress(string line)
    {
        // Arrange
        var alone = new HeaderDictionary { ["Forwarded"] = line };
        var withNext = new HeaderDictionary { ["Forwarded"] = new StringValues([line, "for=203.0.113.5;host=media.example.org"]) };

        // Act
        var malformed = ForwardedHeaderParser.FromForwarded(alone);
        var followed = ForwardedHeaderParser.FromForwarded(withNext);

        // Assert
        malformed.For.Should().Equal([null]);
        malformed.Host.Should().BeNull();
        malformed.Proto.Should().BeNull();
        followed.For.Should().Equal(null, IPAddress.Parse("203.0.113.5"));
        followed.Host.Should().Be("media.example.org");
    }

    /// <summary>
    /// Verifies that the part after a malformed one on the same line, as a proxy appends it with a comma (SEC-R5, M1), is
    /// read: one hop without an address for the broken part, then the longest part after a comma that parses, whose last
    /// element gives proto and host. Nothing before the break is believed.
    /// </summary>
    /// <param name="line">A <c>Forwarded</c> line with a broken part.</param>
    /// <param name="after">The addresses after the hop without one.</param>
    /// <param name="host">The host expected from the last element.</param>
    [Theory]
    [InlineData("for=192.0.2.1;host=evil.example;x=\"open, for=192.0.2.60", "192.0.2.60", null)]
    [InlineData("for=192.0.2.1;x=\"a\"b, for=192.0.2.60;host=media.example.org", "192.0.2.60", "media.example.org")]
    [InlineData("x=\", for=203.0.113.66, for=192.0.2.60", "203.0.113.66,192.0.2.60", null)]
    [InlineData(",x=\", for=192.0.2.60", "192.0.2.60", null)]
    public void FromForwarded_BrokenPartThenElements_KeepsTheElementsAfterIt(string line, string after, string? host)
    {
        // Arrange
        var headers = new HeaderDictionary { ["Forwarded"] = line };

        // Act
        var values = ForwardedHeaderParser.FromForwarded(headers);

        // Assert
        values.For.Should().Equal([null, .. after.Split(',').Select(IPAddress.Parse)]);
        values.Host.Should().Be(host);
        values.Proto.Should().BeNull();
    }

    /// <summary>Verifies that missing headers give an empty chain and no proto or host.</summary>
    [Fact]
    public void Parse_NoHeaders_GivesNothing()
    {
        // Arrange
        var headers = new HeaderDictionary();

        // Act
        var x = ForwardedHeaderParser.FromXForwarded(headers);
        var standard = ForwardedHeaderParser.FromForwarded(headers);

        // Assert
        x.For.Should().BeEmpty();
        x.Proto.Should().BeNull();
        x.Host.Should().BeNull();
        standard.For.Should().BeEmpty();
        standard.Proto.Should().BeNull();
    }
}
