// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.Core.Items.Tags;

/// <summary>A folder tag (ORG-02): the name of a grouping folder, with the key that makes spellings of it equal.</summary>
/// <param name="Key">The name in Unicode normalization form C, in lower case: names with the same key are one tag.</param>
/// <param name="Name">The name as shown (normalization form C).</param>
public readonly record struct FolderTag(string Key, string Name)
{
    /// <summary>The longest tag name kept, in characters; a longer folder name is no tag.</summary>
    public const int MaxLength = 100;

    /// <summary>Makes the key of a name.</summary>
    /// <param name="name">A folder name.</param>
    /// <returns>The name trimmed, in form C and lower case.</returns>
    public static string KeyOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    /// <summary>Makes the tags of a list of folder names.</summary>
    /// <param name="names">The grouping folders, outermost first.</param>
    /// <returns>One tag per distinct key (the first spelling is shown), in the order of the names; empty and over-long names are left out.</returns>
    public static IReadOnlyList<FolderTag> From(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var tags = new List<FolderTag>();
        foreach (var raw in names)
        {
            var name = raw.Trim().Normalize(NormalizationForm.FormC);
            if (name.Length is 0 or > MaxLength)
            {
                continue;
            }

            var key = name.ToLowerInvariant();
            if (seen.Add(key))
            {
                tags.Add(new FolderTag(key, name));
            }
        }

        return tags;
    }
}
