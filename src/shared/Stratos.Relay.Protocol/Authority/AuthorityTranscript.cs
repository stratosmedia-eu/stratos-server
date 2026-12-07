// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>
/// Builds the bytes the registration authority and servers sign (PROTOCOL.md section 13): a domain label and then each field
/// as a 4-byte big-endian length followed by its bytes, like the transcripts of section 4.2.
/// </summary>
internal sealed class AuthorityTranscript
{
    private readonly List<byte[]> _fields = [];

    /// <summary>Starts a transcript with its domain label.</summary>
    /// <param name="label">The ASCII domain label.</param>
    public AuthorityTranscript(string label) => _fields.Add(Encoding.ASCII.GetBytes(label));

    /// <summary>Adds a field of raw bytes.</summary>
    /// <param name="bytes">The field.</param>
    /// <returns>This transcript, for chaining.</returns>
    public AuthorityTranscript Add(ReadOnlySpan<byte> bytes)
    {
        _fields.Add(bytes.ToArray());
        return this;
    }

    /// <summary>Adds a UUID in RFC 9562 byte order.</summary>
    /// <param name="id">The UUID.</param>
    /// <returns>This transcript, for chaining.</returns>
    public AuthorityTranscript Add(Guid id) => Add(id.ToByteArray(bigEndian: true));

    /// <summary>Adds a signed 64-bit big-endian number.</summary>
    /// <param name="value">The number.</param>
    /// <returns>This transcript, for chaining.</returns>
    public AuthorityTranscript Add(long value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(bytes, value);
        return Add(bytes);
    }

    /// <summary>Adds text as UTF-8.</summary>
    /// <param name="text">The text.</param>
    /// <returns>This transcript, for chaining.</returns>
    public AuthorityTranscript Add(string text) => Add(Encoding.UTF8.GetBytes(text));

    /// <summary>Gets the transcript's bytes.</summary>
    /// <returns>The length-prefixed fields, in the order they were added.</returns>
    public byte[] ToArray()
    {
        var length = 0;
        foreach (var field in _fields)
        {
            length += sizeof(int) + field.Length;
        }

        var transcript = new byte[length];
        var position = 0;
        foreach (var field in _fields)
        {
            BinaryPrimitives.WriteUInt32BigEndian(transcript.AsSpan(position), (uint)field.Length);
            position += sizeof(int);
            field.CopyTo(transcript, position);
            position += field.Length;
        }

        return transcript;
    }
}
