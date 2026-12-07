// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Stratos.Plugin.Photos.Reading;

/// <summary>
/// Reads the few EXIF fields Stratos uses (date taken and its offset, camera, orientation, size, GPS place) and the
/// embedded thumbnail, from a TIFF-structured EXIF block. Written for hostile input: every offset is bounds-checked, IFDs
/// are visited once, and entry counts are limited; a damaged block yields what could be read, never an exception.
/// </summary>
public static class ExifReader
{
    /// <summary>The most entries read from one IFD.</summary>
    public const int MaxEntries = 1000;

    private const ushort Make = 0x010F, Model = 0x0110, Orientation = 0x0112, DateTime = 0x0132;
    private const ushort ExifPointer = 0x8769, GpsPointer = 0x8825;
    private const ushort DateTimeOriginal = 0x9003, OffsetTimeOriginal = 0x9011, PixelX = 0xA002, PixelY = 0xA003;
    private const ushort ThumbnailOffset = 0x0201, ThumbnailLength = 0x0202;

    /// <summary>Reads the metadata from an EXIF block.</summary>
    /// <param name="tiff">The block, starting at its TIFF header (<c>II*\0</c> or <c>MM\0*</c>).</param>
    /// <returns>The metadata; <see cref="PhotoMetadata.Empty"/> when the block is not TIFF.</returns>
    public static PhotoMetadata Read(ReadOnlySpan<byte> tiff)
    {
        if (!TryHeader(tiff, out var bigEndian, out var ifd0))
        {
            return PhotoMetadata.Empty;
        }

        var visited = new HashSet<uint>();
        var main = ReadIfd(tiff, ifd0, bigEndian, visited);
        var exif = main.TryGetValue(ExifPointer, out var exifEntry) ? ReadIfd(tiff, Number(tiff, exifEntry, bigEndian) ?? 0, bigEndian, visited) : [];
        var gps = main.TryGetValue(GpsPointer, out var gpsEntry) ? ReadIfd(tiff, Number(tiff, gpsEntry, bigEndian) ?? 0, bigEndian, visited) : [];

        var taken = Text(tiff, exif, DateTimeOriginal, bigEndian) ?? Text(tiff, main, DateTime, bigEndian);
        var offset = Text(tiff, exif, OffsetTimeOriginal, bigEndian);
        var (takenAt, hasOffset) = ParseDate(taken, offset);
        return new PhotoMetadata
        {
            TakenAt = takenAt,
            TakenAtHasOffset = hasOffset,
            Make = Clean(Text(tiff, main, Make, bigEndian)),
            Model = Clean(Text(tiff, main, Model, bigEndian)),
            Orientation = main.TryGetValue(Orientation, out var orientation) && Number(tiff, orientation, bigEndian) is >= 1 and <= 8 and var value ? (int)value : null,
            Width = exif.TryGetValue(PixelX, out var x) && Number(tiff, x, bigEndian) is > 0 and <= 1_000_000 and var width ? (int)width : null,
            Height = exif.TryGetValue(PixelY, out var y) && Number(tiff, y, bigEndian) is > 0 and <= 1_000_000 and var height ? (int)height : null,
            Latitude = Coordinate(tiff, gps, 2, 1, 'S', 90, bigEndian),
            Longitude = Coordinate(tiff, gps, 4, 3, 'W', 180, bigEndian),
        };
    }

    /// <summary>Reads the JPEG thumbnail an EXIF block carries (IFD1).</summary>
    /// <param name="tiff">The block, starting at its TIFF header.</param>
    /// <returns>The thumbnail's bytes, or <c>null</c> when there is none or it lies outside the block.</returns>
    public static byte[]? ReadThumbnail(ReadOnlySpan<byte> tiff)
    {
        if (!TryHeader(tiff, out var bigEndian, out var ifd0) || ifd0 + 2 > tiff.Length)
        {
            return null;
        }

        var count = U16(tiff, (int)ifd0, bigEndian);
        var next = (long)ifd0 + 2 + (count * 12L);
        if (count > MaxEntries || next + 4 > tiff.Length)
        {
            return null;
        }

        var ifd1 = U32(tiff, (int)next, bigEndian);
        var thumb = ReadIfd(tiff, ifd1, bigEndian, [ifd0]);
        if (!thumb.TryGetValue(ThumbnailOffset, out var offsetEntry) || !thumb.TryGetValue(ThumbnailLength, out var lengthEntry)
            || Number(tiff, offsetEntry, bigEndian) is not { } start || Number(tiff, lengthEntry, bigEndian) is not { } length
            || length is 0 or > 1024 * 1024 || start + length > (uint)tiff.Length)
        {
            return null;
        }

        var bytes = tiff.Slice((int)start, (int)length);
        return bytes.Length > 2 && bytes[0] == 0xFF && bytes[1] == 0xD8 ? bytes.ToArray() : null;
    }

    /// <summary>Reads a date as EXIF writes it (<c>2024:07:14 18:05:09</c>) with an optional offset (<c>+02:00</c>).</summary>
    /// <param name="value">The date.</param>
    /// <param name="offset">The offset, or <c>null</c>.</param>
    /// <returns>The time in UTC (local time read as UTC without an offset) and whether the offset was known.</returns>
    internal static (DateTimeOffset? Value, bool HasOffset) ParseDate(string? value, string? offset)
    {
        if (value is null || !System.DateTime.TryParseExact(value.Trim(), "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return (null, false);
        }

        if (offset is { Length: 6 } && TimeSpan.TryParseExact(offset[1..], @"hh\:mm", CultureInfo.InvariantCulture, out var span) && offset[0] is '+' or '-')
        {
            var zone = offset[0] == '-' ? -span : span;
            return zone >= TimeSpan.FromHours(-14) && zone <= TimeSpan.FromHours(14)
                ? (new DateTimeOffset(local, zone).ToUniversalTime(), true)
                : (new DateTimeOffset(local, TimeSpan.Zero), false);
        }

        return (new DateTimeOffset(local, TimeSpan.Zero), false);
    }

    private static bool TryHeader(ReadOnlySpan<byte> tiff, out bool bigEndian, out uint ifd0)
    {
        bigEndian = false;
        ifd0 = 0;
        if (tiff.Length < 8)
        {
            return false;
        }

        if (tiff[0] == 'I' && tiff[1] == 'I')
        {
            bigEndian = false;
        }
        else if (tiff[0] == 'M' && tiff[1] == 'M')
        {
            bigEndian = true;
        }
        else
        {
            return false;
        }

        ifd0 = U32(tiff, 4, bigEndian);
        return U16(tiff, 2, bigEndian) == 42 && ifd0 >= 8 && ifd0 < tiff.Length;
    }

    // One IFD: tag -> (type, count, value or offset field position).
    private static Dictionary<ushort, (ushort Type, uint Count, int Field)> ReadIfd(ReadOnlySpan<byte> tiff, uint offset, bool bigEndian, HashSet<uint> visited)
    {
        var entries = new Dictionary<ushort, (ushort, uint, int)>();
        if (offset < 8 || offset + 2 > tiff.Length || !visited.Add(offset))
        {
            return entries;
        }

        var count = U16(tiff, (int)offset, bigEndian);
        for (var index = 0; index < Math.Min((int)count, MaxEntries); index++)
        {
            var position = (int)offset + 2 + (index * 12);
            if (position + 12 > tiff.Length)
            {
                break;
            }

            entries.TryAdd(U16(tiff, position, bigEndian), (U16(tiff, position + 2, bigEndian), U32(tiff, position + 4, bigEndian), position + 8));
        }

        return entries;
    }

    // SHORT (3) or LONG (4), first value.
    private static uint? Number(ReadOnlySpan<byte> tiff, (ushort Type, uint Count, int Field) entry, bool bigEndian) => entry.Type switch
    {
        3 => U16(tiff, entry.Field, bigEndian),
        4 => U32(tiff, entry.Field, bigEndian),
        _ => null,
    };

    // ASCII (2): inline up to 4 bytes, else at the offset.
    private static string? Text(ReadOnlySpan<byte> tiff, Dictionary<ushort, (ushort Type, uint Count, int Field)> ifd, ushort tag, bool bigEndian)
    {
        if (!ifd.TryGetValue(tag, out var entry) || entry.Type != 2 || entry.Count is 0 or > 256)
        {
            return null;
        }

        var start = entry.Count <= 4 ? entry.Field : (long)U32(tiff, entry.Field, bigEndian);
        if (start < 0 || start + entry.Count > tiff.Length)
        {
            return null;
        }

        var bytes = tiff.Slice((int)start, (int)entry.Count);
        var end = bytes.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end >= 0 ? bytes[..end] : bytes);
    }

    // GPS: three RATIONALs (degrees, minutes, seconds) and a reference letter.
    private static double? Coordinate(ReadOnlySpan<byte> tiff, Dictionary<ushort, (ushort Type, uint Count, int Field)> gps, ushort valueTag, ushort referenceTag, char negative, double limit, bool bigEndian)
    {
        if (!gps.TryGetValue(valueTag, out var entry) || entry.Type != 5 || entry.Count != 3)
        {
            return null;
        }

        var start = (long)U32(tiff, entry.Field, bigEndian);
        if (start + 24 > tiff.Length)
        {
            return null;
        }

        var parts = new double[3];
        for (var index = 0; index < 3; index++)
        {
            var numerator = U32(tiff, (int)start + (index * 8), bigEndian);
            var denominator = U32(tiff, (int)start + (index * 8) + 4, bigEndian);
            if (denominator == 0)
            {
                return null;
            }

            parts[index] = (double)numerator / denominator;
        }

        var degrees = parts[0] + (parts[1] / 60) + (parts[2] / 3600);
        if (degrees > limit)
        {
            return null;
        }

        return Text(tiff, gps, referenceTag, bigEndian) is { Length: > 0 } reference && char.ToUpperInvariant(reference[0]) == negative ? -degrees : degrees;
    }

    private static string? Clean(string? value) => value?.Trim() is { Length: > 0 } text && text.All(character => !char.IsControl(character)) ? text : null;

    private static ushort U16(ReadOnlySpan<byte> data, int offset, bool bigEndian) =>
        offset < 0 || offset + 2 > data.Length ? (ushort)0
        : bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(data[offset..]) : BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);

    private static uint U32(ReadOnlySpan<byte> data, int offset, bool bigEndian) =>
        offset < 0 || offset + 4 > data.Length ? 0u
        : bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data[offset..]) : BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
}
