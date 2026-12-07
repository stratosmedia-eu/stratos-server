// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;

namespace Stratos.Plugin.Photos.Tests.Reading;

/// <summary>
/// Builds photo files in memory for the tests: a TIFF-structured EXIF block (little-endian, as most phones write it)
/// wrapped in a JPEG or in a minimal HEIC (ftyp, meta with iinf/iloc, mdat).
/// </summary>
internal static class TestPhotos
{
    /// <summary>A tiny JPEG used as the EXIF thumbnail (SOI, a comment, EOI).</summary>
    public static readonly byte[] ThumbnailJpeg = [0xFF, 0xD8, 0xFF, 0xFE, 0x00, 0x04, (byte)'h', (byte)'i', 0xFF, 0xD9];

    /// <summary>Builds an EXIF block.</summary>
    /// <param name="taken">DateTimeOriginal as EXIF writes it, or <c>null</c>.</param>
    /// <param name="offset">OffsetTimeOriginal (<c>+02:00</c>), or <c>null</c>.</param>
    /// <param name="withGps">Whether to add a GPS position (45° 48' 49.2" N, 15° 58' 40.8" E: Zagreb).</param>
    /// <param name="withThumbnail">Whether to add an IFD1 JPEG thumbnail.</param>
    /// <returns>The block from its TIFF header on.</returns>
    public static byte[] Exif(string? taken = "2024:07:14 18:05:09", string? offset = "+02:00", bool withGps = true, bool withThumbnail = true)
    {
        var data = new List<byte>();
        var ifd0 = new List<(ushort Tag, ushort Type, uint Count, Func<int, byte[]> Value)>();
        var exif = new List<(ushort Tag, ushort Type, uint Count, Func<int, byte[]> Value)>();
        var gps = new List<(ushort Tag, ushort Type, uint Count, Func<int, byte[]> Value)>();

        // Layout: header (8) | IFD0 | Exif IFD | GPS IFD | IFD1 | data area. Offsets are filled in once sizes are known.
        ifd0.Add((0x010F, 2, 6, _ => Ascii("Apple")));
        ifd0.Add((0x0110, 2, 14, _ => Ascii("iPhone 15 Pro")));
        ifd0.Add((0x0112, 3, 1, _ => Short(6)));
        if (taken is not null)
        {
            exif.Add((0x9003, 2, 20, _ => Ascii(taken)));
        }

        if (offset is not null)
        {
            exif.Add((0x9011, 2, 7, _ => Ascii(offset)));
        }

        exif.Add((0xA002, 4, 1, _ => Long(4032)));
        exif.Add((0xA003, 4, 1, _ => Long(3024)));
        if (withGps)
        {
            gps.Add((1, 2, 2, _ => Ascii("N")));
            gps.Add((2, 5, 3, _ => Rationals((45, 1), (48, 1), (492, 10))));
            gps.Add((3, 2, 2, _ => Ascii("E")));
            gps.Add((4, 5, 3, _ => Rationals((15, 1), (58, 1), (408, 10))));
        }

        int IfdSize(int entries) => 2 + (entries * 12) + 4;
        var ifd0Count = ifd0.Count + 1 + (withGps ? 1 : 0);
        var ifd0At = 8;
        var exifAt = ifd0At + IfdSize(ifd0Count);
        var gpsAt = exifAt + IfdSize(exif.Count);
        var ifd1At = gpsAt + (withGps ? IfdSize(gps.Count) : 0);
        var dataAt = ifd1At + (withThumbnail ? IfdSize(2) : 0);
        var buffer = new List<byte>();
        buffer.AddRange("II"u8.ToArray());
        buffer.AddRange(Short(42));
        buffer.AddRange(Long((uint)ifd0At));
        var area = new List<byte>();

        void WriteIfd(List<(ushort Tag, ushort Type, uint Count, Func<int, byte[]> Value)> entries, uint next)
        {
            buffer.AddRange(Short((ushort)entries.Count));
            foreach (var (tag, type, count, value) in entries)
            {
                buffer.AddRange(Short(tag));
                buffer.AddRange(Short(type));
                buffer.AddRange(Long(count));
                var bytes = value(0);
                if (bytes.Length <= 4)
                {
                    buffer.AddRange(bytes.Concat(new byte[4 - bytes.Length]));
                }
                else
                {
                    buffer.AddRange(Long((uint)(dataAt + area.Count)));
                    area.AddRange(bytes);
                }
            }

            buffer.AddRange(Long(next));
        }

        var main = new List<(ushort, ushort, uint, Func<int, byte[]>)>(ifd0) { (0x8769, 4, 1, _ => Long((uint)exifAt)) };
        if (withGps)
        {
            main.Add((0x8825, 4, 1, _ => Long((uint)gpsAt)));
        }

        WriteIfd(main, withThumbnail ? (uint)ifd1At : 0);
        WriteIfd(exif, 0);
        if (withGps)
        {
            WriteIfd(gps, 0);
        }

        if (withThumbnail)
        {
            var thumbAt = dataAt + area.Count;
            WriteIfd([(0x0201, 4, 1, _ => Long((uint)thumbAt + 0)), (0x0202, 4, 1, _ => Long((uint)ThumbnailJpeg.Length))], 0);

            // The thumbnail's offset was taken before WriteIfd added nothing to the area (both values are inline).
            area.AddRange(ThumbnailJpeg);
        }

        buffer.AddRange(area);
        data.AddRange(buffer);
        return [.. data];
    }

    /// <summary>Wraps an EXIF block in a JPEG (SOI, APP1 Exif, a fake image segment).</summary>
    /// <param name="exif">The block.</param>
    /// <returns>The file's bytes.</returns>
    public static byte[] Jpeg(byte[] exif)
    {
        var payload = "Exif\0\0"u8.ToArray().Concat(exif).ToArray();
        var file = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1 };
        file.AddRange(BigShort((ushort)(payload.Length + 2)));
        file.AddRange(payload);
        file.AddRange([0xFF, 0xDA, 0x00, 0x02, 0x11, 0x22, 0xFF, 0xD9]);
        return [.. file];
    }

    /// <summary>Wraps an EXIF block in a minimal HEIC: ftyp, meta (hdlr, iinf with one infe "Exif", iloc), mdat.</summary>
    /// <param name="exif">The block.</param>
    /// <returns>The file's bytes.</returns>
    public static byte[] Heic(byte[] exif)
    {
        var ftyp = Box("ftyp", [.. "heic"u8.ToArray(), 0, 0, 0, 0, .. "mif1heic"u8.ToArray()]);
        var hdlr = Box("hdlr", [0, 0, 0, 0, 0, 0, 0, 0, .. "pict"u8.ToArray(), .. new byte[12], 0]);
        byte[] infe = Box("infe", [2, 0, 0, 0, .. BigShort(7), .. BigShort(0), .. "Exif"u8.ToArray(), 0]);
        var iinf = Box("iinf", [0, 0, 0, 0, .. BigShort(1), .. infe]);

        // iloc version 0: offset_size 4, length_size 4, base_offset_size 0; one item, one extent. Its offset points into
        // mdat, which comes after meta; the size of meta is known before the offset is written, so build twice.
        byte[] Iloc(uint offset) => Box("iloc", [0, 0, 0, 0, 0x44, 0x00, .. BigShort(1), .. BigShort(7), .. BigShort(0), .. BigShort(1), .. BigLong(offset), .. BigLong((uint)(exif.Length + 4))]);
        var meta = Box("meta", [0, 0, 0, 0, .. hdlr, .. iinf, .. Iloc(0)]);
        var dataOffset = (uint)(ftyp.Length + meta.Length + 8);
        meta = Box("meta", [0, 0, 0, 0, .. hdlr, .. iinf, .. Iloc(dataOffset)]);
        var mdat = Box("mdat", [0, 0, 0, 0, .. exif]);
        return [.. ftyp, .. meta, .. mdat];
    }

    private static byte[] Box(string type, byte[] content) => [.. BigLong((uint)(content.Length + 8)), .. Encoding.ASCII.GetBytes(type), .. content];

    private static byte[] Ascii(string text) => [.. Encoding.ASCII.GetBytes(text), 0];

    private static byte[] Short(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Long(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Rationals(params (uint Numerator, uint Denominator)[] values) =>
        [.. values.SelectMany(value => Long(value.Numerator).Concat(Long(value.Denominator)))];

    private static byte[] BigShort(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] BigLong(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }
}
