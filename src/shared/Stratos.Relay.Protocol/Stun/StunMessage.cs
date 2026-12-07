// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;

namespace Stratos.Relay.Protocol.Stun;

/// <summary>A STUN message that passed <see cref="StunMessageReader.TryRead"/>.</summary>
/// <param name="Type">The message type (method and class), for example <see cref="Stun.BindingRequest"/>.</param>
/// <param name="TransactionId">The 12-byte transaction ID.</param>
/// <param name="Attributes">The attributes in their order, FINGERPRINT included when present.</param>
/// <param name="HasFingerprint">Whether the message ended with a FINGERPRINT, which the reader verified.</param>
public sealed record StunMessage(ushort Type, ReadOnlyMemory<byte> TransactionId, IReadOnlyList<StunField> Attributes, bool HasFingerprint)
{
    /// <summary>
    /// Reads the mapped address of a response: XOR-MAPPED-ADDRESS, or the older MAPPED-ADDRESS when only that is present.
    /// </summary>
    /// <param name="endPoint">The address when present and well formed; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message carries a usable mapped address.</returns>
    public bool TryGetMappedAddress([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IPEndPoint? endPoint)
    {
        foreach (var attribute in Attributes)
        {
            if (attribute.Type == Stun.XorMappedAddress)
            {
                return StunAddress.TryDecode(attribute.Value.Span, TransactionId.Span, xor: true, out endPoint);
            }
        }

        foreach (var attribute in Attributes)
        {
            if (attribute.Type == Stun.MappedAddress)
            {
                return StunAddress.TryDecode(attribute.Value.Span, TransactionId.Span, xor: false, out endPoint);
            }
        }

        endPoint = null;
        return false;
    }
}
