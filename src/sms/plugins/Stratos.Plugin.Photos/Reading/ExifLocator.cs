// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;

namespace Stratos.Plugin.Photos.Reading;

/// <summary>
/// Finds the EXIF block inside a photo file: the <c>APP1 Exif</c> segment of a JPEG, or the <c>Exif</c> item of a HEIC
/// or HEIF file (ISO base media boxes: <c>meta</c> → <c>iinf</c> and <c>iloc</c>). Reads only what it needs, with every
/// size and offset checked against the file.
/// </summary>
public static class ExifLocator
{
    /// <summary>The largest EXIF block read, in bytes.</summary>
    public const int MaxExifBytes = 1024 * 1024;

    private const int MaxBoxes = 1000;

    /// <summary>Finds and reads the EXIF block.</summary>
    /// <param name="file">The file, readable and seekable.</param>
    /// <returns>The block from its TIFF header on, or <c>null</c> when the file has none or is not a JPEG or HEIC.</returns>
    /// <exception cref="IOException">Thrown when reading the file itself fails.</exception>
    public static byte[]? Find(Stream file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var head = ReadAt(file, 0, 12);
        if (head is null)
        {
            return null;
        }

        if (head[0] == 0xFF && head[1] == 0xD8)
        {
            return FromJpeg(file);
        }

        return head.AsSpan(4, 4).SequenceEqual("ftyp"u8) ? FromIsoMedia(file) : null;
    }

    // JPEG: markers until the image data starts (SOS); APP1 that begins "Exif\0\0" holds the TIFF block.
    private static byte[]? FromJpeg(Stream file)
    {
        long position = 2;
        for (var segment = 0; segment < 100; segment++)
        {
            var marker = ReadAt(file, position, 4);
            if (marker is null || marker[0] != 0xFF || marker[1] is 0xDA or 0xD9)
            {
                return null;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(marker.AsSpan(2));
            if (length < 2)
            {
                return null;
            }

            if (marker[1] == 0xE1 && length > 8 && ReadAt(file, position + 4, length - 2) is { } payload && payload.AsSpan(0, 6).SequenceEqual("Exif\0\0"u8))
            {
                return payload[6..];
            }

            position += 2 + length;
        }

        return null;
    }

    // HEIC/HEIF: the top-level "meta" box lists items (iinf/infe) and where they lie (iloc); the "Exif" item's data
    // starts with a 4-byte offset to its TIFF header.
    private static byte[]? FromIsoMedia(Stream file)
    {
        if (FindBox(file, 0, file.Length, "meta") is not { } meta)
        {
            return null;
        }

        // meta is a full box: 4 bytes of version and flags before its children.
        var childrenStart = meta.Start + 4;
        if (FindBox(file, childrenStart, meta.End, "iinf") is not { } iinf || FindBox(file, childrenStart, meta.End, "iloc") is not { } iloc
            || ExifItemId(file, iinf) is not { } itemId || Location(file, iloc, itemId) is not { } location
            || location.Length is < 8 or > MaxExifBytes || ReadAt(file, location.Offset, (int)location.Length) is not { } data)
        {
            return null;
        }

        var tiffStart = 4 + BinaryPrimitives.ReadUInt32BigEndian(data);
        return tiffStart < data.Length ? data[(int)tiffStart..] : null;
    }

    private static (long Start, long End)? FindBox(Stream file, long from, long to, string type)
    {
        var position = from;
        for (var index = 0; index < MaxBoxes && position + 8 <= to; index++)
        {
            if (ReadAt(file, position, 8) is not { } bytes)
            {
                return null;
            }

            long size = BinaryPrimitives.ReadUInt32BigEndian(bytes);
            var headerSize = 8L;
            if (size == 1)
            {
                if (ReadAt(file, position + 8, 8) is not { } large)
                {
                    return null;
                }

                size = (long)BinaryPrimitives.ReadUInt64BigEndian(large);
                headerSize = 16;
            }
            else if (size == 0)
            {
                size = to - position;
            }

            if (size < headerSize || position + size > to)
            {
                return null;
            }

            if (bytes.AsSpan(4, 4).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(type)))
            {
                return (position + headerSize, position + size);
            }

            position += size;
        }

        return null;
    }

    // iinf (full box): entry count, then "infe" boxes; version 2/3 infe: item_ID, protection index, item_type.
    private static uint? ExifItemId(Stream file, (long Start, long End) iinf)
    {
        if (ReadAt(file, iinf.Start, 6) is not { } head)
        {
            return null;
        }

        var version = head[0];
        long position = iinf.Start + (version == 0 ? 6 : 8);
        for (var index = 0; index < MaxBoxes && position + 8 <= iinf.End; index++)
        {
            if (ReadAt(file, position, 8) is not { } box)
            {
                return null;
            }

            var size = BinaryPrimitives.ReadUInt32BigEndian(box);
            if (size < 8 || position + size > iinf.End)
            {
                return null;
            }

            if (box.AsSpan(4, 4).SequenceEqual("infe"u8) && size >= 20 && ReadAt(file, position + 8, (int)Math.Min(size - 8, 64)) is { } infe)
            {
                var infeVersion = infe[0];
                if (infeVersion >= 2)
                {
                    var idSize = infeVersion == 2 ? 2 : 4;
                    var id = idSize == 2 ? BinaryPrimitives.ReadUInt16BigEndian(infe.AsSpan(4)) : BinaryPrimitives.ReadUInt32BigEndian(infe.AsSpan(4));
                    var typeAt = 4 + idSize + 2;
                    if (infe.Length >= typeAt + 4 && infe.AsSpan(typeAt, 4).SequenceEqual("Exif"u8))
                    {
                        return id;
                    }
                }
            }

            position += size;
        }

        return null;
    }

    // iloc (full box, versions 0–2): the first extent of the item (construction method 0, file offset).
    private static (long Offset, long Length)? Location(Stream file, (long Start, long End) iloc, uint itemId)
    {
        var length = iloc.End - iloc.Start;
        if (length is < 8 or > MaxExifBytes || ReadAt(file, iloc.Start, (int)length) is not { } box)
        {
            return null;
        }

        var reader = new BoxReader(box);
        var version = reader.Byte();
        reader.Skip(3);
        var sizes = reader.Byte();
        var more = reader.Byte();
        int offsetSize = sizes >> 4, lengthSize = sizes & 0xF, baseOffsetSize = more >> 4, indexSize = version is 1 or 2 ? more & 0xF : 0;
        var count = (int)Math.Min(version < 2 ? reader.Read(2) : reader.Read(4), MaxBoxes);
        for (var item = 0; item < count && !reader.Failed; item++)
        {
            var id = version < 2 ? reader.Read(2) : reader.Read(4);
            var method = version is 1 or 2 ? reader.Read(2) & 0xF : 0;
            reader.Skip(2);
            var baseOffset = reader.Read(baseOffsetSize);
            var extents = (int)reader.Read(2);
            long? first = null, firstLength = null;
            for (var extent = 0; extent < extents && !reader.Failed; extent++)
            {
                reader.Read(indexSize);
                var extentOffset = reader.Read(offsetSize);
                var extentLength = reader.Read(lengthSize);
                first ??= (long)(baseOffset + extentOffset);
                firstLength ??= (long)extentLength;
            }

            if (id == itemId && method == 0 && first is { } offset && firstLength is { } size && !reader.Failed)
            {
                return (offset, size);
            }
        }

        return null;
    }

    private static byte[]? ReadAt(Stream file, long offset, int count)
    {
        if (offset < 0 || count <= 0 || offset + count > file.Length)
        {
            return null;
        }

        file.Seek(offset, SeekOrigin.Begin);
        var buffer = new byte[count];
        file.ReadExactly(buffer);
        return buffer;
    }

    // Big-endian fields of 0, 2, 4, or 8 bytes; a read past the end sets Failed and returns 0.
    private ref struct BoxReader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _position;

        public bool Failed { get; private set; }

        public byte Byte() => (byte)Read(1);

        public void Skip(int count) => _position += count;

        public ulong Read(int size)
        {
            if (size == 0)
            {
                return 0;
            }

            if (size is not (1 or 2 or 4 or 8) || _position < 0 || _position + size > _data.Length)
            {
                Failed = true;
                return 0;
            }

            var span = _data.Slice(_position, size);
            _position += size;
            return size switch
            {
                1 => span[0],
                2 => BinaryPrimitives.ReadUInt16BigEndian(span),
                4 => BinaryPrimitives.ReadUInt32BigEndian(span),
                _ => BinaryPrimitives.ReadUInt64BigEndian(span),
            };
        }
    }
}
