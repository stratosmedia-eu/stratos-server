// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Store;

/// <summary>Orders Semantic Versioning 2.0.0 versions (§11 of the specification): build metadata is ignored.</summary>
public static class SemanticVersion
{
    /// <summary>Compares two versions that are valid Semantic Versioning 2.0.0.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns>Less than zero when <paramref name="left"/> comes first, zero when they rank the same, else more than zero.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    public static int Compare(string left, string right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var (leftCore, leftPre) = Split(left);
        var (rightCore, rightPre) = Split(right);
        for (var i = 0; i < 3; i++)
        {
            var order = CompareNumeric(leftCore[i], rightCore[i]);
            if (order != 0)
            {
                return order;
            }
        }

        // A version without a pre-release ranks above one with it; otherwise compare identifier by identifier.
        if (leftPre.Length == 0 || rightPre.Length == 0)
        {
            return (leftPre.Length == 0, rightPre.Length == 0) switch { (true, true) => 0, (true, false) => 1, _ => -1 };
        }

        for (var i = 0; i < Math.Min(leftPre.Length, rightPre.Length); i++)
        {
            var (a, b) = (leftPre[i], rightPre[i]);
            var (aNumeric, bNumeric) = (a.All(char.IsAsciiDigit), b.All(char.IsAsciiDigit));
            var order = (aNumeric, bNumeric) switch
            {
                (true, true) => CompareNumeric(a, b),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(a, b),
            };
            if (order != 0)
            {
                return Math.Sign(order);
            }
        }

        return leftPre.Length.CompareTo(rightPre.Length);
    }

    private static (string[] Core, string[] PreRelease) Split(string version)
    {
        var withoutBuild = version.Split('+', 2)[0];
        var parts = withoutBuild.Split('-', 2);
        return (parts[0].Split('.'), parts.Length == 2 ? parts[1].Split('.') : []);
    }

    // Numeric identifiers have no leading zeros (the format check refuses them), so the longer one is larger.
    private static int CompareNumeric(string a, string b) => a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b) switch { > 0 => 1, < 0 => -1, _ => 0 };
}
