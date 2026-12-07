// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>An FFmpeg encoder name for <c>-c:v</c>, <c>-c:a</c>, or <c>-c:s</c>, or <see cref="Copy"/>.</summary>
/// <remarks>Whether this FFmpeg build has the encoder is in <c>FfmpegCapabilities</c> (ENG-01); this type only keeps the name well-formed.</remarks>
public readonly record struct FfmpegCodec
{
    /// <summary>Creates a codec value.</summary>
    /// <param name="name">The encoder name (<c>libx264</c>, <c>aac</c>); lower-case letters, digits, <c>_</c>.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is not such a name.</exception>
    public FfmpegCodec(string name) => Name = FfmpegName.Require(name, nameof(name));

    /// <summary>Gets the stream copied as it is (remux, direct stream).</summary>
    public static FfmpegCodec Copy { get; } = new("copy");

    /// <summary>Gets the software H.264 encoder.</summary>
    public static FfmpegCodec Libx264 { get; } = new("libx264");

    /// <summary>Gets FFmpeg's native AAC encoder.</summary>
    public static FfmpegCodec Aac { get; } = new("aac");

    /// <summary>Gets the encoder name.</summary>
    public string Name { get; }

    /// <summary>Returns the encoder name.</summary>
    /// <returns><see cref="Name"/>.</returns>
    public override string ToString() => Name;
}
