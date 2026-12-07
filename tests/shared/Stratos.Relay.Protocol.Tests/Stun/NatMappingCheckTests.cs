// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.Relay.Protocol.Stun;

namespace Stratos.Relay.Protocol.Tests.Stun;

/// <summary>Tests the baseline NAT check and the STUN client with a fake transport (SMRS-02.5a).</summary>
public sealed class NatMappingCheckTests
{
    private static readonly IPEndPoint RelayA = new(IPAddress.Parse("198.51.100.1"), 3478);
    private static readonly IPEndPoint RelayB = new(IPAddress.Parse("203.0.113.9"), 3478);
    private static readonly TimeSpan[] OneShort = [TimeSpan.FromMilliseconds(10)];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the same reflexive address from both relays is an endpoint-independent mapping.</summary>
    [Fact]
    public async Task RunAsync_SameMappingFromBoth_EndpointIndependent()
    {
        // Arrange
        var mapped = new IPEndPoint(IPAddress.Parse("192.0.2.50"), 41000);
        var transport = new FakeTransport { [RelayA] = mapped, [RelayB] = mapped };

        // Act
        var result = await new NatMappingCheck(new StunClient(transport, OneShort)).RunAsync(RelayA, RelayB, Ct);

        // Assert
        result.Mapping.Should().Be(NatMapping.EndpointIndependent);
        result.First.Should().Be(mapped);
        result.Second.Should().Be(mapped);
    }

    /// <summary>Verifies that another port at the second relay is an endpoint-dependent (symmetric) mapping.</summary>
    [Fact]
    public async Task RunAsync_OtherPortAtSecond_EndpointDependent()
    {
        // Arrange
        var transport = new FakeTransport
        {
            [RelayA] = new IPEndPoint(IPAddress.Parse("192.0.2.50"), 41000),
            [RelayB] = new IPEndPoint(IPAddress.Parse("192.0.2.50"), 41001),
        };

        // Act
        var result = await new NatMappingCheck(new StunClient(transport, OneShort)).RunAsync(RelayA, RelayB, Ct);

        // Assert
        result.Mapping.Should().Be(NatMapping.EndpointDependent);
    }

    /// <summary>Verifies that a relay that does not answer gives an unknown verdict, not a guess.</summary>
    [Fact]
    public async Task RunAsync_SecondSilent_Unknown()
    {
        // Arrange
        var transport = new FakeTransport { [RelayA] = new IPEndPoint(IPAddress.Parse("192.0.2.50"), 41000) };

        // Act
        var result = await new NatMappingCheck(new StunClient(transport, OneShort)).RunAsync(RelayA, RelayB, Ct);

        // Assert
        result.Mapping.Should().Be(NatMapping.Unknown);
        result.Second.Should().BeNull();
    }

    /// <summary>Verifies that two endpoints on one IP address are refused: they tell nothing about the mapping.</summary>
    [Fact]
    public async Task RunAsync_SameAddressTwice_Throws()
    {
        // Arrange
        var check = new NatMappingCheck(new StunClient(new FakeTransport(), OneShort));

        // Act
        var act = () => check.RunAsync(RelayA, new IPEndPoint(RelayA.Address, 3479), Ct);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>Verifies that the client retransmits with the same transaction ID and takes the answer to a later attempt.</summary>
    [Fact]
    public async Task QueryAsync_FirstAttemptLost_RetriesWithSameTransaction()
    {
        // Arrange
        var mapped = new IPEndPoint(IPAddress.Parse("192.0.2.50"), 41000);
        var transport = new FakeTransport { [RelayA] = mapped };
        transport.DropFirst = 1;
        var client = new StunClient(transport, [TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10)]);

        // Act
        var result = await client.QueryAsync(RelayA, Ct);

        // Assert
        result.Should().Be(mapped);
        transport.Requests.Should().HaveCount(2);
        transport.Requests[0].AsSpan(8, 12).ToArray().Should().Equal(transport.Requests[1].AsSpan(8, 12).ToArray());
    }

    /// <summary>Verifies that answers which do not belong to the request are not taken.</summary>
    /// <param name="kind">What is wrong with the answer.</param>
    [Theory]
    [InlineData("other-transaction")]
    [InlineData("error-response")]
    [InlineData("no-address")]
    [InlineData("garbage")]
    public void TryAccept_AnswerNotForRequest_Refuses(string kind)
    {
        // Arrange
        var transactionId = new byte[12];
        transactionId[0] = 7;
        var mapped = new IPEndPoint(IPAddress.Loopback, 5000);
        var answer = kind switch
        {
            "other-transaction" => StunMessageWriter.WriteBindingSuccess(new byte[12], mapped, fingerprint: true),
            "error-response" => StunMessageWriter.WriteUnknownAttributes(transactionId, [0x0042], fingerprint: true),
            "no-address" => StunMessageWriter.WriteBindingRequest(transactionId),
            _ => [1, 2, 3],
        };

        // Act + Assert
        StunClient.TryAccept(answer, transactionId, out _).Should().BeFalse();
    }

    /// <summary>A transport that answers each server with a fixed mapped address, or not at all.</summary>
    private sealed class FakeTransport : Dictionary<IPEndPoint, IPEndPoint>, IStunTransport
    {
        public int DropFirst { get; set; }

        public List<byte[]> Requests { get; } = [];

        public ValueTask<byte[]?> ExchangeAsync(IPEndPoint server, ReadOnlyMemory<byte> request, TimeSpan timeout, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(request.ToArray());
                if (DropFirst > 0)
                {
                    DropFirst--;
                    return ValueTask.FromResult<byte[]?>(null);
                }
            }

            if (!TryGetValue(server, out var mapped))
            {
                return ValueTask.FromResult<byte[]?>(null);
            }

            StunMessageReader.TryRead(request.Span, out var parsed).Should().BeTrue();
            return ValueTask.FromResult<byte[]?>(StunMessageWriter.WriteBindingSuccess(parsed!.TransactionId.Span, mapped, parsed.HasFingerprint));
        }
    }
}
