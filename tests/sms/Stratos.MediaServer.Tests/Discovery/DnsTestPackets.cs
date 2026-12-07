// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;

namespace Stratos.MediaServer.Tests.Discovery;

/// <summary>A record as the tests read it back from a response.</summary>
internal sealed record ReadRecord(string Name, ushort Type, bool CacheFlush, uint Ttl, byte[] Data, int DataOffset);

/// <summary>Test-side DNS packets: queries written by hand and responses read independently of the code under test.</summary>
internal static class DnsTestPackets
{
    public static byte[] Query(ushort id, params (string Name, ushort Type, bool Unicast)[] questions)
    {
        var bytes = new List<byte> { (byte)(id >> 8), (byte)id, 0, 0, 0, (byte)questions.Length, 0, 0, 0, 0, 0, 0 };
        foreach (var (name, type, unicast) in questions)
        {
            foreach (var label in name.Split('.'))
            {
                var data = Encoding.UTF8.GetBytes(label);
                bytes.Add((byte)data.Length);
                bytes.AddRange(data);
            }

            bytes.AddRange([0, (byte)(type >> 8), (byte)type, unicast ? (byte)0x80 : (byte)0, 1]);
        }

        return [.. bytes];
    }

    /// <summary>Reads every answer and additional record (names may be compressed, as other responders write them).</summary>
    public static (ushort Id, ushort Flags, int Questions, IReadOnlyList<ReadRecord> Records) ReadResponse(byte[] packet)
    {
        var id = BinaryPrimitives.ReadUInt16BigEndian(packet);
        var flags = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(2));
        var questions = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(4));
        var count = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(6)) + BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(8)) + BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(10));
        var offset = 12;
        for (var i = 0; i < questions; i++)
        {
            ReadName(packet, ref offset);
            offset += 4;
        }

        var records = new List<ReadRecord>();
        for (var i = 0; i < count; i++)
        {
            var name = ReadName(packet, ref offset);
            var type = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(offset));
            var recordClass = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(offset + 2));
            var ttl = BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(offset + 4));
            var length = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(offset + 8));
            offset += 10;
            records.Add(new ReadRecord(name, type, (recordClass & 0x8000) != 0, ttl, packet.AsSpan(offset, length).ToArray(), offset));
            offset += length;
        }

        return (id, flags, questions, records);
    }

    public static string ReadName(byte[] packet, ref int offset)
    {
        var labels = new List<string>();
        var position = offset;
        var jumped = false;
        while (packet[position] != 0)
        {
            if ((packet[position] & 0xC0) == 0xC0)
            {
                if (!jumped)
                {
                    offset = position + 2;
                }

                jumped = true;
                position = ((packet[position] & 0x3F) << 8) | packet[position + 1];
                continue;
            }

            labels.Add(Encoding.UTF8.GetString(packet, position + 1, packet[position]));
            position += 1 + packet[position];
        }

        if (!jumped)
        {
            offset = position + 1;
        }

        return string.Join('.', labels);
    }

    public static IReadOnlyList<string> Txt(byte[] data)
    {
        var entries = new List<string>();
        for (var i = 0; i < data.Length; i += 1 + data[i])
        {
            entries.Add(Encoding.UTF8.GetString(data, i + 1, data[i]));
        }

        return entries;
    }
}
