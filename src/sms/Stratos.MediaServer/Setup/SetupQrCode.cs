// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Net.Codecrete.QrCodeGenerator;

namespace Stratos.MediaServer.Setup;

/// <summary>Draws a QR code with block characters, for the server's log (AUTH-08.3).</summary>
/// <remarks>
/// Each character holds two rows of modules (<c>█ ▀ ▄</c> and space), so the code keeps its square shape in a
/// terminal. Light modules and the quiet zone are drawn as blocks and dark modules are left blank, which gives a
/// correct code on the usual dark terminal background (as <c>qrencode -t UTF8</c> does); on a light background the
/// code shows inverted, which phone cameras read as well. The encoder is Net.Codecrete.QrCodeGenerator (MIT).
/// </remarks>
internal static class SetupQrCode
{
    /// <summary>The light border around the code, in modules: the four the QR standard asks for.</summary>
    public const int QuietZone = 4;

    /// <summary>Draws the QR code of a text, with medium error correction.</summary>
    /// <param name="text">The text, such as a setup link.</param>
    /// <returns>The lines of the drawing, joined with <see cref="Environment.NewLine"/>, without a line break at the end.</returns>
    public static string Render(string text)
    {
        var qr = QrCode.EncodeText(text, QrCode.Ecc.Medium);
        var size = qr.Size + (2 * QuietZone);
        var lines = new StringBuilder();
        for (var row = 0; row < size; row += 2)
        {
            if (row > 0)
            {
                lines.Append(Environment.NewLine);
            }

            for (var column = 0; column < size; column++)
            {
                var top = IsLight(qr, column, row, size);

                // Below the last row is the terminal's own background: dark, like a dark module.
                var bottom = row + 1 < size && IsLight(qr, column, row + 1, size);
                lines.Append((top, bottom) switch
                {
                    (true, true) => '█',
                    (true, false) => '▀',
                    (false, true) => '▄',
                    _ => ' ',
                });
            }
        }

        return lines.ToString();
    }

    private static bool IsLight(QrCode qr, int column, int row, int size)
    {
        var x = column - QuietZone;
        var y = row - QuietZone;
        var inCode = x >= 0 && y >= 0 && x < size - (2 * QuietZone) && y < size - (2 * QuietZone);
        return !inCode || !qr.GetModule(x, y);
    }
}
