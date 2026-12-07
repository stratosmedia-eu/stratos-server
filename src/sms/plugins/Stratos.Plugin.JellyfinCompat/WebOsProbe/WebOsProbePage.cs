// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.WebOsProbe;

/// <summary>Reads the probe page, which is compiled into the assembly so that the server needs no file beside it.</summary>
internal static class WebOsProbePage
{
    /// <summary>The logical name of the embedded page (<c>WebOsProbe/probe.html</c> in the project).</summary>
    public const string ResourceName = "probe.html";

    /// <summary>Reads the page as UTF-8 text.</summary>
    /// <returns>The HTML of the probe page.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the page is missing from the assembly, which is a build error.</exception>
    public static string Read()
    {
        using var stream = typeof(WebOsProbePage).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The embedded resource '{ResourceName}' is missing from the plugin.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
