// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Creates and runs the regular expressions of the naming rules. File names come from users' disks, so every
/// expression has a match timeout and a length limit, and both count as "no match" instead of stalling a scan.
/// </summary>
internal static class NamingRegex
{
    /// <summary>
    /// The longest text an expression is run on, in characters. No file system hands out a longer path for a
    /// media file (Linux stops at 4096 bytes), and several of the expressions take time that grows with the
    /// square of the length, so anything longer is "no match" without being looked at (SEC-03.0).
    /// </summary>
    public const int MaxInputLength = 4096;

    private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Creates a case-insensitive, culture-invariant, compiled expression with the shared timeout.</summary>
    /// <param name="pattern">The regular expression.</param>
    /// <returns>The compiled expression.</returns>
    public static Regex Create(string pattern)
    {
        return new Regex(
            pattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
            _matchTimeout);
    }

    /// <summary>Matches <paramref name="input"/> and treats a timeout as no match.</summary>
    /// <param name="regex">The expression to run.</param>
    /// <param name="input">The text to match.</param>
    /// <returns>The successful match, or <c>null</c> when nothing matched, the match timed out, or the text is longer than <see cref="MaxInputLength"/>.</returns>
    public static Match? TryMatch(Regex regex, string input)
    {
        if (input.Length > MaxInputLength)
        {
            return null;
        }

        try
        {
            var match = regex.Match(input);
            return match.Success ? match : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }
}
