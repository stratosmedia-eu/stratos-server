// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;

namespace Stratos.MediaServer.Configuration;

/// <summary>API compatibility settings for retired native API versions.</summary>
internal sealed class ApiVersioningOptions
{
    /// <summary>The configuration section name.</summary>
    public const string SectionName = "Api";

    /// <summary>Gets or sets versions that have reached their announced removal date.</summary>
    public List<RetiredApiVersion>? RetiredVersions { get; set; } = [];

    /// <summary>Validates retired API version entries before the server starts.</summary>
    /// <param name="options">The bound settings.</param>
    /// <returns><see langword="true"/> when every entry has a valid version, sunset date, and later successor.</returns>
    public static bool IsValid(ApiVersioningOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.RetiredVersions is null)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in options.RetiredVersions)
        {
            if (entry is null
                || entry.Version is not { } version
                || !TryReadVersion(version, out var retiredNumber)
                || !DateOnly.TryParseExact(entry.Sunset, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                || !TryReadVersion(entry.Successor, out var successorNumber)
                || successorNumber <= retiredNumber
                || !seen.Add(version))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool TryReadVersion(string? value, out int number)
    {
        number = 0;
        return value is { Length: > 1 }
            && (value[0] is 'v' or 'V')
            && int.TryParse(value.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out number)
            && number >= 0
            && value.AsSpan(1).SequenceEqual(number.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>A version that returns 410 with its announced sunset and successor.</summary>
internal sealed class RetiredApiVersion
{
    /// <summary>Gets or sets the route version, such as <c>v0</c>.</summary>
    public string? Version { get; set; }

    /// <summary>Gets or sets the planned removal date in ISO format (<c>yyyy-MM-dd</c>).</summary>
    public string? Sunset { get; set; }

    /// <summary>Gets or sets the successor version, such as <c>v1</c>.</summary>
    public string? Successor { get; set; }
}
