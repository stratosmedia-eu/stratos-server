// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Accounts;

/// <summary>The built-in profile avatars (PROF-09): a fixed set of pictures the server ships, each with a stable identifier.</summary>
/// <remarks>
/// The identifier is the picture's file name in the brand set without its number and extension. The pictures are
/// served by the host under <c>/api/v1/avatars/{size}/{id}.webp</c>; a profile stores only the identifier.
/// </remarks>
public static class AvatarCatalog
{
    /// <summary>Gets the identifiers of the built-in avatars, in display order.</summary>
    public static IReadOnlyList<string> Ids { get; } =
    [
        "ringed-ocean",
        "amethyst-crystal",
        "amber-comet",
        "forest-world",
        "lunar-arch",
        "observatory",
        "celestial-shell",
        "glacier-moon",
        "solar-sail",
        "copper-dunes",
        "aurora-crown",
        "stellar-spindle",
        "tidal-sphere",
        "moon-garden",
        "orbital-lantern",
        "nebula-vortex",
        "kids-cloud-world",
        "kids-moon-balloon",
        "kids-rainbow-comet",
        "kids-mushroom-moon",
        "kids-star-island",
        "kids-ringed-peach",
        "kids-crystal-garden",
        "kids-tiny-rocket",
    ];

    /// <summary>Tells whether an identifier names a built-in avatar.</summary>
    /// <param name="id">The identifier to check.</param>
    /// <returns><c>true</c> for a built-in avatar.</returns>
    public static bool Contains(string? id) => id is not null && Ids.Contains(id, StringComparer.Ordinal);

    /// <summary>
    /// Gives a profile its default avatar: one picked by the random tail of the profile's UUIDv7, so it looks random,
    /// differs between the profiles of a household, and never changes by itself (PROF-09).
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <returns>An identifier from <see cref="Ids"/>.</returns>
    public static string DefaultFor(Guid profileId)
    {
        Span<byte> bytes = stackalloc byte[16];
        profileId.TryWriteBytes(bytes, bigEndian: true, out _);
        return Ids[(int)(BitConverter.ToUInt32(bytes[12..]) % (uint)Ids.Count)];
    }

    /// <summary>Gets the display name of an avatar, for example "Ringed ocean".</summary>
    /// <param name="id">The avatar identifier.</param>
    /// <returns>The words of the identifier with a capital first letter.</returns>
    public static string NameOf(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        var words = id.Replace('-', ' ');
        return char.ToUpperInvariant(words[0]) + words[1..];
    }
}
