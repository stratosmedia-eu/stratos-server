// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Stratos.Plugin.JellyfinCompat.WebOsProbe;

/// <summary>Turns a probe report into the text that goes to the log: one <c>name=value</c> pair per fact, with control characters removed.</summary>
internal static class WebOsProbeFacts
{
    /// <summary>The longest name or value written to the log, in characters.</summary>
    public const int MaxLength = 200;

    private const int MaxDepth = 4;

    /// <summary>Describes a report as text for the log.</summary>
    /// <param name="report">The report: a JSON object. Nested objects are named with dots, arrays by index.</param>
    /// <returns>The facts, separated by <c>"; "</c>.</returns>
    public static string Describe(JsonElement report)
    {
        var parts = new List<string>();
        Flatten(report, string.Empty, 0, parts);
        return string.Join("; ", parts);
    }

    private static void Flatten(JsonElement element, string name, int depth, List<string> parts)
    {
        if (element.ValueKind == JsonValueKind.Object && depth < MaxDepth)
        {
            foreach (var property in element.EnumerateObject())
            {
                Flatten(property.Value, Join(name, property.Name), depth + 1, parts);
            }

            return;
        }

        if (element.ValueKind == JsonValueKind.Array && depth < MaxDepth)
        {
            var index = 0;
            foreach (var item in element.EnumerateArray())
            {
                Flatten(item, Join(name, index.ToString(CultureInfo.InvariantCulture)), depth + 1, parts);
                index++;
            }

            return;
        }

        var value = element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.GetRawText();
        parts.Add($"{Clean(name)}={Clean(value)}");
    }

    private static string Join(string name, string part) => name.Length == 0 ? part : name + "." + part;

    // Line and paragraph separators (U+2028, U+2029) are no control characters, but log viewers break lines on them;
    // format characters (bidirectional overrides) can make a line read differently (SEC-R4, L1).
    private static string Clean(string text) => string.Concat(text
        .Where(character => !char.IsControl(character) && char.GetUnicodeCategory(character) is not (UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Format))
        .Take(MaxLength));
}
