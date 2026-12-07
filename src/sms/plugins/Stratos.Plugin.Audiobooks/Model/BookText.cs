// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.Plugin.Audiobooks.Model;

/// <summary>How the audiobooks plugin cleans the names it stores (people, series, chapter titles).</summary>
public static class BookText
{
    /// <summary>The largest number of characters in a stored name.</summary>
    public const int MaxLength = 500;

    /// <summary>
    /// Cleans a name: Unicode NFC, control characters removed, runs of white space folded to one space, trimmed, cut to
    /// <see cref="MaxLength"/>.
    /// </summary>
    /// <param name="value">The name as found.</param>
    /// <returns>The clean name, or <c>null</c> when nothing is left.</returns>
    public static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var character in value.Normalize(NormalizationForm.FormC))
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (char.IsControl(character))
            {
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        if (builder.Length == 0)
        {
            return null;
        }

        // Never cut a surrogate pair in half.
        var length = Math.Min(builder.Length, MaxLength);
        if (length < builder.Length && char.IsHighSurrogate(builder[length - 1]))
        {
            length--;
        }

        return builder.ToString(0, length);
    }

    /// <summary>Gets the key that makes two spellings of a name the same person or series in one library.</summary>
    /// <param name="value">The name as found.</param>
    /// <returns><c>name:</c> and the clean name in lower case, or <c>null</c> when the name is empty.</returns>
    public static string? IdentityKey(string? value) => Clean(value) is { } clean ? "name:" + clean.ToLowerInvariant() : null;
}
