// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;

namespace Stratos.Relay.Protocol;

/// <summary>The binary fields of the protocol: unpadded base64url, one spelling per value.</summary>
public static class RelayEncoding
{
    /// <summary>Encodes bytes as unpadded base64url.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The text.</returns>
    public static string Encode(ReadOnlySpan<byte> bytes) => Base64Url.EncodeToString(bytes);

    /// <summary>
    /// Decodes a field that must hold exactly <paramref name="length"/> bytes. Only the canonical spelling is accepted:
    /// no padding, no white space, no stray bits, so one value has one text.
    /// </summary>
    /// <param name="text">The received text.</param>
    /// <param name="length">The exact number of bytes the field holds.</param>
    /// <param name="bytes">The bytes when the text is acceptable; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the text decodes to exactly <paramref name="length"/> bytes.</returns>
    public static bool TryDecodeExact(string? text, int length, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out byte[]? bytes)
    {
        bytes = null;
        if (text is null || text.Length != Base64Url.GetEncodedLength(length))
        {
            return false;
        }

        // DecodeFromChars reports bad input as a status; the Try… overload throws on it.
        var buffer = new byte[length];
        if (Base64Url.DecodeFromChars(text, buffer, out var consumed, out var written) != System.Buffers.OperationStatus.Done
            || consumed != text.Length || written != length
            || !string.Equals(Base64Url.EncodeToString(buffer), text, StringComparison.Ordinal))
        {
            return false;
        }

        bytes = buffer;
        return true;
    }
}
