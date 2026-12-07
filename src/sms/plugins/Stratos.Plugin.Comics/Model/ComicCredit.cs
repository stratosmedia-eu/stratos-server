// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Comics.Model;

/// <summary>A person credited on a comic, with the role ComicInfo.xml gives (<c>writer</c>, <c>penciller</c>, …).</summary>
/// <param name="Role">The role, lower case: <c>writer</c>, <c>penciller</c>, <c>inker</c>, <c>colorist</c>, <c>letterer</c>, <c>coverArtist</c>, <c>editor</c>, <c>translator</c>.</param>
/// <param name="Name">The name as credited.</param>
public sealed record ComicCredit(string Role, string Name)
{
    /// <summary>The roles ComicInfo.xml has, by element name, with the key stored for each.</summary>
    public static IReadOnlyList<(string Element, string Role)> Roles { get; } =
    [
        ("Writer", "writer"), ("Penciller", "penciller"), ("Inker", "inker"), ("Colorist", "colorist"),
        ("Letterer", "letterer"), ("CoverArtist", "coverArtist"), ("Editor", "editor"), ("Translator", "translator"),
    ];
}
