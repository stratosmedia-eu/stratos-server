// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming.Decisions;

/// <summary>
/// Maps a file extension to the container name device profiles use (STR-02): <c>m4v</c> is <c>mp4</c>, <c>m2ts</c> and
/// <c>mts</c> are <c>ts</c>, <c>mpg</c> is <c>mpeg</c>. Anything else is the extension itself.
/// </summary>
public static class ContainerNames
{
    private static readonly Dictionary<string, string> _aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["m4v"] = "mp4",
        ["m4a"] = "mp4",
        ["m2ts"] = "ts",
        ["mts"] = "ts",
        ["mpg"] = "mpeg",
        ["vob"] = "mpeg",
        ["wmv"] = "asf",
        ["wma"] = "asf",
        ["oga"] = "ogg",
        ["ogv"] = "ogg",
    };

    /// <summary>Gets the profile name of a container.</summary>
    /// <param name="extension">The extension, with or without a dot, any case.</param>
    /// <returns>The name, lower case.</returns>
    public static string Normalize(string extension)
    {
        ArgumentNullException.ThrowIfNull(extension);

        var name = extension.TrimStart('.').ToLowerInvariant();
        return _aliases.TryGetValue(name, out var alias) ? alias : name;
    }
}
