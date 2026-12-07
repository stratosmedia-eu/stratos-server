// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Items.Images;

/// <summary>What the server learns about an original: its size and its BlurHash.</summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="BlurHash">The BlurHash.</param>
public sealed record ImageAnalysis(int Width, int Height, string BlurHash);

/// <summary>The output formats the server writes.</summary>
public enum ImageFormat
{
    /// <summary>JPEG, for pictures without transparency.</summary>
    Jpeg,

    /// <summary>WebP, for clients that accept it.</summary>
    WebP,

    /// <summary>PNG, for transparent pictures (logos) to clients without WebP.</summary>
    Png,
}

/// <summary>Reads and resizes pictures. The implementation lives in the host so that Core knows no imaging library.</summary>
public interface IImageProcessor
{
    /// <summary>Reads the size of an image and computes its BlurHash.</summary>
    /// <param name="data">The encoded image (JPEG, PNG, WebP).</param>
    /// <returns>The analysis, or <see cref="ImageErrors.Unreadable"/>.</returns>
    Result<ImageAnalysis> Analyze(ReadOnlySpan<byte> data);

    /// <summary>Scales an image and encodes it.</summary>
    /// <param name="data">The encoded original.</param>
    /// <param name="request">The wanted size.</param>
    /// <param name="format">The output format.</param>
    /// <returns>The encoded image, or <see cref="ImageErrors.Unreadable"/>.</returns>
    Result<byte[]> Render(ReadOnlySpan<byte> data, ImageRequest request, ImageFormat format);
}
