// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Audiobooks.Enrichment;

// Numeric runs compare by value without parsing or overflowing. Disc folders therefore precede chapter filenames.
internal sealed class AudiobookFileOrder : IComparer<string>
{
    internal static readonly AudiobookFileOrder Instance = new();
    /// <inheritdoc/>
    public int Compare(string? x, string? y)
    {
        if (x is null || y is null) return StringComparer.Ordinal.Compare(x, y);
        var a = 0;
        var b = 0;
        while (a < x.Length && b < y.Length)
        {
            if (char.IsAsciiDigit(x[a]) && char.IsAsciiDigit(y[b]))
            {
                var aEnd = a;
                var bEnd = b;
                while (aEnd < x.Length && char.IsAsciiDigit(x[aEnd])) aEnd++;
                while (bEnd < y.Length && char.IsAsciiDigit(y[bEnd])) bEnd++;
                while (a < aEnd - 1 && x[a] == '0') a++;
                while (b < bEnd - 1 && y[b] == '0') b++;
                var length = (aEnd - a).CompareTo(bEnd - b);
                if (length != 0) return length;
                var value = x.AsSpan(a, aEnd - a).CompareTo(y.AsSpan(b, bEnd - b), StringComparison.Ordinal);
                if (value != 0) return value;
                a = aEnd;
                b = bEnd;
            }
            else
            {
                var value = char.ToUpperInvariant(x[a++]).CompareTo(char.ToUpperInvariant(y[b++]));
                if (value != 0) return value;
            }
        }

        var remaining = (x.Length - a).CompareTo(y.Length - b);
        return remaining != 0 ? remaining : StringComparer.Ordinal.Compare(x, y);
    }
}
