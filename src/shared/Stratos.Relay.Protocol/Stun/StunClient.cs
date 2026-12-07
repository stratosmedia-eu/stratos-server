// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Security.Cryptography;

namespace Stratos.Relay.Protocol.Stun;

/// <summary>
/// Asks a STUN server for the caller's reflexive address with a Binding request (RFC 8489), retransmitted with the same
/// transaction ID when no answer comes. Only a success response with the request's transaction ID, a valid FINGERPRINT
/// when it has one, and a mapped address counts.
/// </summary>
/// <param name="transport">The UDP socket the requests leave from.</param>
/// <param name="attemptTimeouts">How long each attempt waits; <c>null</c> means <see cref="DefaultAttemptTimeouts"/>.</param>
public sealed class StunClient(IStunTransport transport, IReadOnlyList<TimeSpan>? attemptTimeouts = null)
{
    /// <summary>The default waits: 0.5 s, 1 s, 2 s, so a lost datagram costs seconds, not the whole check.</summary>
    public static IReadOnlyList<TimeSpan> DefaultAttemptTimeouts { get; } =
        [TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)];

    private readonly IStunTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));
    private readonly IReadOnlyList<TimeSpan> _attemptTimeouts = attemptTimeouts ?? DefaultAttemptTimeouts;

    /// <summary>Asks one server for the reflexive address.</summary>
    /// <param name="server">The STUN server.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The reflexive endpoint, or <c>null</c> when no acceptable answer came.</returns>
    public async Task<IPEndPoint?> QueryAsync(IPEndPoint server, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        var transactionId = RandomNumberGenerator.GetBytes(Stun.TransactionIdBytes);
        var request = StunMessageWriter.WriteBindingRequest(transactionId);
        foreach (var timeout in _attemptTimeouts)
        {
            var answer = await _transport.ExchangeAsync(server, request, timeout, cancellationToken).ConfigureAwait(false);
            if (answer is not null && TryAccept(answer, transactionId, out var mapped))
            {
                return mapped;
            }
        }

        return null;
    }

    /// <summary>Checks an answer against the request.</summary>
    /// <param name="answer">The received bytes.</param>
    /// <param name="transactionId">The request's transaction ID.</param>
    /// <param name="mapped">The reflexive endpoint when the answer is acceptable.</param>
    /// <returns><c>true</c> when the answer is acceptable.</returns>
    internal static bool TryAccept(ReadOnlySpan<byte> answer, ReadOnlySpan<byte> transactionId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IPEndPoint? mapped)
    {
        mapped = null;
        if (!StunMessageReader.TryRead(answer, out var message)
            || message.Type != Stun.BindingSuccess
            || !message.TransactionId.Span.SequenceEqual(transactionId)
            || !message.TryGetMappedAddress(out var endPoint))
        {
            return false;
        }

        mapped = endPoint.Address.IsIPv4MappedToIPv6 ? new IPEndPoint(endPoint.Address.MapToIPv4(), endPoint.Port) : endPoint;
        return true;
    }
}
