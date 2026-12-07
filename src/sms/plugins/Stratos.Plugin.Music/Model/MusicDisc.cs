// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Model;

/// <summary>A disc of an album that has a name of its own (<c>DISCSUBTITLE</c>).</summary>
public sealed record MusicDisc
{
    /// <summary>Initializes a disc.</summary>
    /// <param name="number">The disc number, 1 or more.</param>
    /// <param name="subtitle">The disc's name; cleaned with <see cref="MusicText.Clean"/>.</param>
    /// <exception cref="ArgumentException">Thrown when the number is below 1 or the subtitle is empty.</exception>
    public MusicDisc(int number, string subtitle)
    {
        Number = number >= 1 ? number : throw new ArgumentException("A disc number is 1 or more.", nameof(number));
        Subtitle = MusicText.Clean(subtitle) ?? throw new ArgumentException("A disc subtitle is not empty.", nameof(subtitle));
    }

    /// <summary>Gets the disc number.</summary>
    public int Number { get; }

    /// <summary>Gets the disc's name.</summary>
    public string Subtitle { get; }
}
