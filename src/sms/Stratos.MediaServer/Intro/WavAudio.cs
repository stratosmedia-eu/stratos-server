// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;

namespace Stratos.MediaServer.Intro;

/// <summary>
/// Reads the length of the PCM WAV files FFmpeg cuts for fingerprinting, and keeps the last part of one. The fingerprint job
/// needs this because a container's stated duration can be longer than its audio (GAPS #138), so a cut near the end can come
/// back short or empty.
/// </summary>
internal static class WavAudio
{
    private const int HeaderBytes = 44;

    /// <summary>Gets how much audio a WAV file holds.</summary>
    /// <param name="path">The WAV file.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The length in milliseconds; 0 when the file has no audio or is not a PCM WAV file.</returns>
    public static async Task<long> DurationMsAsync(string path, CancellationToken cancellationToken)
    {
        var layout = await ReadLayoutAsync(path, cancellationToken).ConfigureAwait(false);
        return layout is { } found && found.ByteRate > 0 ? found.DataBytes * 1000 / found.ByteRate : 0;
    }

    /// <summary>Writes the last part of a WAV file to a new file.</summary>
    /// <param name="source">The WAV file to read.</param>
    /// <param name="destination">The WAV file to write (replaced when it exists).</param>
    /// <param name="tailMs">How much to keep from the end; the whole file when it is shorter.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The length that was kept, in milliseconds; 0 (and no file) when the source holds no audio.</returns>
    public static async Task<long> WriteTailAsync(string source, string destination, long tailMs, CancellationToken cancellationToken)
    {
        if (await ReadLayoutAsync(source, cancellationToken).ConfigureAwait(false) is not { } layout || layout.ByteRate <= 0 || layout.DataBytes <= 0)
        {
            return 0;
        }

        var keep = Math.Min(layout.DataBytes, tailMs * layout.ByteRate / 1000);
        keep -= keep % Math.Max(1, (int)layout.BlockAlign);
        if (keep <= 0)
        {
            return 0;
        }

        var header = new byte[HeaderBytes];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)(HeaderBytes - 8 + keep));
        "WAVEfmt "u8.CopyTo(header.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(22), layout.Channels);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), layout.SampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28), (uint)layout.ByteRate);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(32), layout.BlockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(34), layout.BitsPerSample);
        "data"u8.CopyTo(header.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), (uint)keep);

        await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        input.Seek(layout.DataOffset + layout.DataBytes - keep, SeekOrigin.Begin);
        await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await output.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        var buffer = new byte[81920];
        var left = keep;
        while (left > 0)
        {
            var read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            left -= read;
        }

        return keep * 1000 / layout.ByteRate;
    }

    private static async Task<WavLayout?> ReadLayoutAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        var head = new byte[12];
        if (await stream.ReadAsync(head, cancellationToken).ConfigureAwait(false) < head.Length
            || !head.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !head.AsSpan(8, 4).SequenceEqual("WAVE"u8))
        {
            return null;
        }

        ushort channels = 0, blockAlign = 0, bits = 0;
        uint sampleRate = 0;
        long byteRate = 0;
        var chunk = new byte[8];
        while (await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false) == chunk.Length)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(4));
            if (chunk.AsSpan(0, 4).SequenceEqual("fmt "u8) && size >= 16)
            {
                var format = new byte[16];
                if (await stream.ReadAsync(format, cancellationToken).ConfigureAwait(false) < format.Length)
                {
                    return null;
                }

                channels = BinaryPrimitives.ReadUInt16LittleEndian(format.AsSpan(2));
                sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(format.AsSpan(4));
                byteRate = BinaryPrimitives.ReadUInt32LittleEndian(format.AsSpan(8));
                blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(format.AsSpan(12));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(format.AsSpan(14));
                stream.Seek(size - 16 + (size % 2), SeekOrigin.Current);
            }
            else if (chunk.AsSpan(0, 4).SequenceEqual("data"u8))
            {
                var offset = stream.Position;
                var available = stream.Length - offset;
                var bytes = size == uint.MaxValue || size > available ? available : size;
                return new WavLayout(channels, sampleRate, byteRate, blockAlign, bits, offset, bytes);
            }
            else
            {
                stream.Seek(size + (size % 2), SeekOrigin.Current);
            }
        }

        return null;
    }

    private readonly record struct WavLayout(ushort Channels, uint SampleRate, long ByteRate, ushort BlockAlign, ushort BitsPerSample, long DataOffset, long DataBytes);
}
