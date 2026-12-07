// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text;

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests the signaling messages of SMRS-02 (round trip, strict forms, limits) and their readers under fuzz.</summary>
public sealed class RelaySignalMessageTests
{
    private static readonly string Session = RelaySessionIds.Create();

    private static readonly RelayCandidate[] Candidates =
    [
        new(RelayCandidateKinds.Host, "192.168.1.20", 41000),
        new(RelayCandidateKinds.ServerReflexive, "2001:db8::7", 41000),
    ];

    /// <summary>Verifies that every new message survives a write and a read unchanged.</summary>
    [Fact]
    public void WriteThenRead_EveryMessage_RoundTrips()
    {
        // Act + Assert
        RelayMessageReader.TryReadConnected(RelayMessageWriter.Write(new RelayConnected(Session)), out var connected, out _).Should().BeTrue();
        connected!.Session.Should().Be(Session);

        var key = RelayEncoding.Encode(new byte[32]);
        RelayMessageReader.TryReadSessionOpen(RelayMessageWriter.Write(new SessionOpen(Session, key)), out var open, out _).Should().BeTrue();
        open!.ClientKey.Should().Be(key);

        RelayMessageReader.TryReadOffer(RelayMessageWriter.Write(new SignalOffer(Session, Candidates)), out var offer, out _).Should().BeTrue();
        offer!.Candidates.Should().Equal(Candidates);

        RelayMessageReader.TryReadAnswer(RelayMessageWriter.Write(new SignalAnswer(Session, [])), out var answer, out _).Should().BeTrue();
        answer!.Candidates.Should().BeEmpty();

        RelayMessageReader.TryReadCandidates(RelayMessageWriter.Write(new SignalCandidates(Session, Candidates)), out var more, out _).Should().BeTrue();
        more!.Candidates.Should().Equal(Candidates);

        RelayMessageReader.TryReadPunchStart(RelayMessageWriter.Write(new PunchStart(Session, 500)), out var start, out _).Should().BeTrue();
        start!.DelayMs.Should().Be(500);

        RelayMessageReader.TryReadSessionClose(RelayMessageWriter.Write(new SessionClose(Session, SessionCloseReasons.Expired)), out var close, out _).Should().BeTrue();
        close!.Reason.Should().Be(SessionCloseReasons.Expired);
    }

    /// <summary>Verifies that a candidate in any form but the canonical one is refused, and the whole message with it.</summary>
    /// <param name="kind">The candidate's kind.</param>
    /// <param name="address">The candidate's address text.</param>
    /// <param name="port">The candidate's port.</param>
    [Theory]
    [InlineData("relay", "192.0.2.1", 1000)]
    [InlineData("host", "1", 1000)]
    [InlineData("host", "192.0.2.01", 1000)]
    [InlineData("host", "::ffff:192.0.2.1", 1000)]
    [InlineData("host", "fe80::1%2", 1000)]
    [InlineData("host", "2001:DB8::1", 1000)]
    [InlineData("host", "0.0.0.0", 1000)]
    [InlineData("host", "::", 1000)]
    [InlineData("host", "255.255.255.255", 1000)]
    [InlineData("host", "224.0.0.1", 1000)]
    [InlineData("host", "ff02::1", 1000)]
    [InlineData("host", "example.org", 1000)]
    [InlineData("host", "192.0.2.1", 0)]
    [InlineData("host", "192.0.2.1", 65536)]
    public void TryReadOffer_BadCandidate_Malformed(string kind, string address, int port)
    {
        // Arrange
        var message = RelayMessageWriter.Write(new SignalOffer(Session, [Candidates[0], new(kind, address, port)]));

        // Act
        var ok = RelayMessageReader.TryReadOffer(message, out var offer, out var error);

        // Assert
        ok.Should().BeFalse();
        offer.Should().BeNull();
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>Verifies that more candidates than the protocol allows in one message is a limit, not a parse error.</summary>
    [Fact]
    public void TryReadCandidates_OverLimit_LimitExceeded()
    {
        // Arrange
        var many = Enumerable.Range(1, RelayProtocol.MaxCandidatesPerMessage + 1).Select(i => new RelayCandidate("host", $"192.0.2.{i}", 1000)).ToArray();

        // Act
        var ok = RelayMessageReader.TryReadCandidates(RelayMessageWriter.Write(new SignalCandidates(Session, many)), out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.LimitExceeded);
    }

    /// <summary>Verifies that a candidates message must carry at least one candidate.</summary>
    [Fact]
    public void TryReadCandidates_Empty_Malformed()
    {
        // Act
        var ok = RelayMessageReader.TryReadCandidates(RelayMessageWriter.Write(new SignalCandidates(Session, [])), out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>Verifies that fields outside their forms are refused: session IDs, keys, delays, reasons.</summary>
    /// <param name="json">The message.</param>
    [Theory]
    [InlineData("""{"v":1,"type":"relay.connected","session":"short"}""")]
    [InlineData("""{"v":1,"type":"relay.connected","session":"AAAAAAAAAAAAAAAAAAAAAA=="}""")]
    [InlineData("""{"v":1,"type":"relay.connected"}""")]
    [InlineData("""{"v":1,"type":"punch.start","session":"AAAAAAAAAAAAAAAAAAAAAA","delayMs":-1}""")]
    [InlineData("""{"v":1,"type":"punch.start","session":"AAAAAAAAAAAAAAAAAAAAAA","delayMs":5001}""")]
    [InlineData("""{"v":1,"type":"session.close","session":"AAAAAAAAAAAAAAAAAAAAAA","reason":"bored"}""")]
    [InlineData("""{"v":1,"type":"session.open","session":"AAAAAAAAAAAAAAAAAAAAAA","clientKey":"AAAA"}""")]
    [InlineData("""{"v":1,"type":"signal.offer","session":"AAAAAAAAAAAAAAAAAAAAAA","candidates":null}""")]
    [InlineData("""{"v":1,"type":"signal.offer","session":"AAAAAAAAAAAAAAAAAAAAAA","candidates":[null]}""")]
    [InlineData("""{"v":1,"type":"signal.offer","session":"AAAAAAAAAAAAAAAAAAAAAA","candidates":[{"kind":"host","address":"192.0.2.1"}]}""")]
    public void Readers_FieldOutOfForm_Refused(string json)
    {
        // Arrange
        var message = Encoding.UTF8.GetBytes(json);

        // Act
        var ok = RelayMessageParser.TryParse(message, out var envelope, out _) && envelope.Type switch
        {
            RelayMessageTypes.RelayConnected => RelayMessageReader.TryReadConnected(message, out _, out _),
            RelayMessageTypes.PunchStart => RelayMessageReader.TryReadPunchStart(message, out _, out _),
            RelayMessageTypes.SessionClose => RelayMessageReader.TryReadSessionClose(message, out _, out _),
            RelayMessageTypes.SessionOpen => RelayMessageReader.TryReadSessionOpen(message, out _, out _),
            _ => RelayMessageReader.TryReadOffer(message, out _, out _),
        };

        // Assert
        ok.Should().BeFalse();
    }

    /// <summary>Verifies that a candidate made from an IPv4-mapped endpoint is written as plain IPv4 and reads back.</summary>
    [Fact]
    public void From_MappedEndPoint_WritesIPv4()
    {
        // Act
        var candidate = RelayCandidate.From(RelayCandidateKinds.ServerReflexive, new IPEndPoint(IPAddress.Parse("192.0.2.1").MapToIPv6(), 5000));

        // Assert
        candidate.Address.Should().Be("192.0.2.1");
        candidate.TryGetEndPoint(out var endPoint).Should().BeTrue();
        endPoint.Should().Be(new IPEndPoint(IPAddress.Parse("192.0.2.1"), 5000));
    }

    /// <summary>Verifies that random and mutated input never makes the new readers throw (fuzz).</summary>
    [Fact]
    public void Readers_RandomAndMutatedInput_NeverThrow()
    {
        var random = new Random(202);
        var seeds = new[]
        {
            RelayMessageWriter.Write(new SignalOffer(Session, Candidates)),
            RelayMessageWriter.Write(new PunchStart(Session, 10)),
            RelayMessageWriter.Write(new SessionOpen(Session, RelayEncoding.Encode(new byte[32]))),
            RelayMessageWriter.Write(new ClientConnect(Guid.CreateVersion7().ToString("D"), "a", 1, "b")),
        };

        for (var i = 0; i < 20_000; i++)
        {
            var message = seeds[i % seeds.Length].ToArray();
            if (i % 3 == 0)
            {
                message = new byte[random.Next(0, 300)];
                random.NextBytes(message);
            }
            else
            {
                message[random.Next(message.Length)] = (byte)random.Next(256);
            }

            var act = () =>
            {
                RelayMessageReader.TryReadOffer(message, out _, out _);
                RelayMessageReader.TryReadAnswer(message, out _, out _);
                RelayMessageReader.TryReadCandidates(message, out _, out _);
                RelayMessageReader.TryReadPunchStart(message, out _, out _);
                RelayMessageReader.TryReadSessionOpen(message, out _, out _);
                RelayMessageReader.TryReadSessionClose(message, out _, out _);
                RelayMessageReader.TryReadConnected(message, out _, out _);
                RelayMessageReader.TryReadConnect(message, out _, out _);
            };
            act.Should().NotThrow();
        }
    }
}
