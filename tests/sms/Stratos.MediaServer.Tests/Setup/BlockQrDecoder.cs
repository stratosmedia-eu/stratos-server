// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace Stratos.MediaServer.Tests.Setup;

/// <summary>Reads a QR code drawn with block characters back to its text, as a phone camera would, with ZXing.Net (Apache-2.0).</summary>
internal static class BlockQrDecoder
{
    private const int PixelsPerModule = 4;

    /// <summary>The dark terminal background drawn around the code, in modules.</summary>
    private const int Background = 6;

    /// <summary>Decodes the drawing: a block is light, a blank is dark, and each character holds two rows.</summary>
    /// <param name="drawing">The lines of the drawing.</param>
    /// <returns>The text of the code, or <c>null</c> when no code was found.</returns>
    public static string? Decode(string drawing)
    {
        var lines = drawing.Split(Environment.NewLine);
        var columns = lines.Max(line => line.Length);
        var modules = new bool[lines.Length * 2, columns];
        for (var line = 0; line < lines.Length; line++)
        {
            for (var column = 0; column < lines[line].Length; column++)
            {
                (bool top, bool bottom) = lines[line][column] switch
                {
                    '█' => (true, true),
                    '▀' => (true, false),
                    '▄' => (false, true),
                    ' ' => (false, false),
                    var other => throw new System.FormatException($"'{other}' is not a block character."),
                };
                modules[line * 2, column] = top;
                modules[(line * 2) + 1, column] = bottom;
            }
        }

        var width = (columns + (2 * Background)) * PixelsPerModule;
        var height = ((lines.Length * 2) + (2 * Background)) * PixelsPerModule;
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var row = (y / PixelsPerModule) - Background;
                var column = (x / PixelsPerModule) - Background;
                var light = row >= 0 && column >= 0 && row < modules.GetLength(0) && column < columns && modules[row, column];
                pixels[(y * width) + x] = light ? byte.MaxValue : byte.MinValue;
            }
        }

        var bitmap = new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(pixels, width, height, RGBLuminanceSource.BitmapFormat.Gray8)));
        return new QRCodeReader().decode(bitmap, new Dictionary<DecodeHintType, object> { [DecodeHintType.TRY_HARDER] = true })?.Text;
    }
}
