// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;

namespace Stratos.MediaServer.Discovery;

/// <summary>A question of an mDNS query.</summary>
internal sealed record MdnsQuestion(DnsName Name, ushort Type, bool WantsUnicast);

/// <summary>A resource record to send; <see cref="Data"/> is the encoded RDATA.</summary>
internal sealed record MdnsRecord(DnsName Name, ushort Type, bool CacheFlush, uint Ttl, byte[] Data);

/// <summary>
/// The parts of the DNS wire format (RFC 1035, RFC 6762) the responder needs: reading the questions of a query and
/// writing a response. Written without name compression (allowed; the answers stay far below one packet).
/// </summary>
internal static class MdnsWire
{
    public const ushort TypeA = 1;
    public const ushort TypePtr = 12;
    public const ushort TypeTxt = 16;
    public const ushort TypeAaaa = 28;
    public const ushort TypeSrv = 33;
    public const ushort TypeAny = 255;

    private const ushort ClassInternet = 1;
    private const ushort TopBit = 0x8000;
    private const int HeaderLength = 12;
    private const int MaxPointerJumps = 16;

    /// <summary>Reads the ID and the questions of a query. Answers, responses and malformed packets give <see langword="false"/>.</summary>
    public static bool TryReadQuery(ReadOnlySpan<byte> packet, out ushort id, out IReadOnlyList<MdnsQuestion> questions)
    {
        id = 0;
        questions = [];
        if (packet.Length < HeaderLength)
        {
            return false;
        }

        id = BinaryPrimitives.ReadUInt16BigEndian(packet);
        var flags = BinaryPrimitives.ReadUInt16BigEndian(packet[2..]);
        var count = BinaryPrimitives.ReadUInt16BigEndian(packet[4..]);

        // A response (QR set) or anything but a standard query (opcode 0) is not for us; RFC 6762 §18.3 ignores it.
        if ((flags & 0x8000) != 0 || ((flags >> 11) & 0xF) != 0 || count is 0 or > 64)
        {
            return false;
        }

        var offset = HeaderLength;
        var read = new List<MdnsQuestion>(count);
        for (var i = 0; i < count; i++)
        {
            if (!TryReadName(packet, ref offset, out var name) || offset + 4 > packet.Length)
            {
                return false;
            }

            var type = BinaryPrimitives.ReadUInt16BigEndian(packet[offset..]);
            var questionClass = BinaryPrimitives.ReadUInt16BigEndian(packet[(offset + 2)..]);
            offset += 4;
            if ((questionClass & 0x7FFF) is ClassInternet or 255)
            {
                read.Add(new MdnsQuestion(name, type, (questionClass & TopBit) != 0));
            }
        }

        questions = read;
        return true;
    }

    /// <summary>
    /// Writes a response. A multicast response has ID 0 and no questions; a reply to a legacy unicast query (RFC 6762
    /// §6.7) repeats its ID and questions.
    /// </summary>
    public static byte[] WriteResponse(IReadOnlyList<MdnsRecord> answers, IReadOnlyList<MdnsRecord> additional, ushort id = 0, IReadOnlyList<MdnsQuestion>? questions = null)
    {
        var buffer = new List<byte>(512);
        WriteUInt16(buffer, id);
        WriteUInt16(buffer, 0x8400); // response, authoritative answer
        WriteUInt16(buffer, (ushort)(questions?.Count ?? 0));
        WriteUInt16(buffer, (ushort)answers.Count);
        WriteUInt16(buffer, 0);
        WriteUInt16(buffer, (ushort)additional.Count);
        foreach (var question in questions ?? [])
        {
            WriteName(buffer, question.Name);
            WriteUInt16(buffer, question.Type);
            WriteUInt16(buffer, ClassInternet);
        }

        foreach (var record in answers.Concat(additional))
        {
            WriteName(buffer, record.Name);
            WriteUInt16(buffer, record.Type);
            WriteUInt16(buffer, (ushort)(ClassInternet | (record.CacheFlush ? TopBit : 0)));
            WriteUInt32(buffer, record.Ttl);
            WriteUInt16(buffer, (ushort)record.Data.Length);
            buffer.AddRange(record.Data);
        }

        return [.. buffer];
    }

    public static byte[] PtrData(DnsName target) => NameBytes(target);

    public static byte[] SrvData(ushort port, DnsName target)
    {
        var data = new List<byte>(6 + 64);
        WriteUInt16(data, 0); // priority
        WriteUInt16(data, 0); // weight
        WriteUInt16(data, port);
        WriteName(data, target);
        return [.. data];
    }

    /// <summary>TXT RDATA: each entry as a length byte and its bytes; an empty list is one empty string (RFC 6763 §6.1).</summary>
    public static byte[] TxtData(IReadOnlyList<string> entries)
    {
        if (entries.Count == 0)
        {
            return [0];
        }

        var data = new List<byte>();
        foreach (var entry in entries)
        {
            var bytes = Encoding.UTF8.GetBytes(entry);
            if (bytes.Length > 255)
            {
                throw new ArgumentException("A TXT entry is at most 255 bytes.", nameof(entries));
            }

            data.Add((byte)bytes.Length);
            data.AddRange(bytes);
        }

        return [.. data];
    }

    public static byte[] NameBytes(DnsName name)
    {
        var data = new List<byte>();
        WriteName(data, name);
        return [.. data];
    }

    private static bool TryReadName(ReadOnlySpan<byte> packet, ref int offset, out DnsName name)
    {
        name = null!;
        var labels = new List<string>();
        var position = offset;
        var jumped = false;
        var jumps = 0;
        while (true)
        {
            if (position >= packet.Length)
            {
                return false;
            }

            var length = packet[position];
            if ((length & 0xC0) == 0xC0)
            {
                // A pointer to an earlier name (RFC 1035 §4.1.4); a loop guard stops crafted packets.
                if (position + 1 >= packet.Length || ++jumps > MaxPointerJumps)
                {
                    return false;
                }

                var target = ((length & 0x3F) << 8) | packet[position + 1];
                if (!jumped)
                {
                    offset = position + 2;
                    jumped = true;
                }

                position = target;
                continue;
            }

            if ((length & 0xC0) != 0)
            {
                return false;
            }

            if (length == 0)
            {
                if (!jumped)
                {
                    offset = position + 1;
                }

                name = new DnsName(labels);
                return labels.Count <= 128;
            }

            if (position + 1 + length > packet.Length)
            {
                return false;
            }

            labels.Add(Encoding.UTF8.GetString(packet.Slice(position + 1, length)));
            position += 1 + length;
        }
    }

    private static void WriteName(List<byte> buffer, DnsName name)
    {
        foreach (var label in name.Labels)
        {
            var bytes = Encoding.UTF8.GetBytes(label);
            if (bytes.Length is 0 or > DnsName.MaxLabelBytes)
            {
                throw new ArgumentException($"A DNS label is 1 to 63 bytes: '{label}'.", nameof(name));
            }

            buffer.Add((byte)bytes.Length);
            buffer.AddRange(bytes);
        }

        buffer.Add(0);
    }

    private static void WriteUInt16(List<byte> buffer, ushort value)
    {
        buffer.Add((byte)(value >> 8));
        buffer.Add((byte)value);
    }

    private static void WriteUInt32(List<byte> buffer, uint value)
    {
        WriteUInt16(buffer, (ushort)(value >> 16));
        WriteUInt16(buffer, (ushort)value);
    }
}
