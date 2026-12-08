// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Setup;
using ZXing.Common;
using ZXing.QrCode.Internal;

namespace Stratos.MediaServer.Tests.Setup;

/// <summary>Reads the exact module grid in a terminal drawing with the ZXing.Net QR data decoder.</summary>
internal static class BlockQrDecoder
{
    /// <summary>Decodes a square drawing surrounded by a light quiet zone.</summary>
    /// <param name="drawing">The block character rows.</param>
    /// <returns>The decoded text, or <c>null</c> for an unreadable drawing.</returns>
    public static string? Decode(string drawing)
    {
        var lines = drawing.Split(Environment.NewLine);
        var size = lines[0].Length;
        var border = SetupQrCode.QuietZone;
        var codeSize = size - (2 * border);
        if (codeSize < 21 || (codeSize - 21) % 4 != 0 || lines.Length != (size + 1) / 2 || lines.Any(line => line.Length != size))
        {
            return null;
        }

        // Every glyph gives the exact module positions. The image detector's alignment search is for camera input.
        var modules = new BitMatrix(codeSize);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var (top, bottom) = lines[y / 2][x] switch
                {
                    '█' => (true, true),
                    '▀' => (true, false),
                    '▄' => (false, true),
                    ' ' => (false, false),
                    var other => throw new FormatException($"'{other}' is not a block character."),
                };

                var light = y % 2 == 0 ? top : bottom;
                if (y < border || y >= size - border || x < border || x >= size - border)
                {
                    if (!light)
                    {
                        return null;
                    }
                }
                else
                {
                    modules[x - border, y - border] = !light;
                }
            }
        }

        return new Decoder().decode(modules, null)?.Text;
    }
}
