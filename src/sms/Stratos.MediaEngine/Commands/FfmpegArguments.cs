// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;

namespace Stratos.MediaEngine.Commands;

/// <summary>Writes typed values as FFmpeg arguments.</summary>
internal static class FfmpegArguments
{
    /// <summary>Writes milliseconds as seconds with a <c>.</c> (<c>12.345</c>), whatever the server's culture.</summary>
    /// <param name="milliseconds">The time; 0 or more.</param>
    /// <param name="parameterName">The caller's parameter, for the exception.</param>
    /// <returns>The argument.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="milliseconds"/> is negative.</exception>
    public static string Seconds(long milliseconds, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds, parameterName);
        return (milliseconds / 1000m).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Writes a positive whole number.</summary>
    /// <param name="value">The number; more than 0.</param>
    /// <param name="parameterName">The caller's parameter, for the exception.</param>
    /// <returns>The argument.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="value"/> is 0 or less.</exception>
    public static string Positive(long value, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, parameterName);
        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Checks a free-text value: anything an argument list can carry, that is, no NUL.</summary>
    /// <param name="value">The value.</param>
    /// <param name="parameterName">The caller's parameter, for the exception.</param>
    /// <returns><paramref name="value"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="value"/> contains NUL.</exception>
    public static string Value(string value, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(value, parameterName);
        return value.Contains('\0', StringComparison.Ordinal)
            ? throw new ArgumentException("An argument cannot contain a NUL character.", parameterName)
            : value;
    }

    /// <summary>Checks that a codec value was created through its constructor.</summary>
    /// <param name="codec">The codec.</param>
    /// <param name="parameterName">The caller's parameter, for the exception.</param>
    /// <returns>The encoder name.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="codec"/> is <c>default</c>.</exception>
    public static string Codec(FfmpegCodec codec, string parameterName) =>
        codec.Name ?? throw new ArgumentException("The codec has no name.", parameterName);
}
