// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming;

/// <summary>How long a stream token is valid (STR-01.2): the duration of the media plus a margin, clamped.</summary>
/// <remarks>
/// A player keeps the stream URL for the whole playback and cannot swap it mid-stream, so the token has to outlive the
/// film; a pause longer than the margin is what the client's refresh (a new playback-info, reopened at the position) is
/// for. A token is never extended in place.
/// </remarks>
public static class StreamTokenLifetime
{
    /// <summary>Gets the time added to the duration of the media.</summary>
    public static TimeSpan Margin { get; } = TimeSpan.FromMinutes(30);

    /// <summary>Gets the shortest lifetime.</summary>
    public static TimeSpan Minimum { get; } = TimeSpan.FromHours(1);

    /// <summary>Gets the longest lifetime.</summary>
    public static TimeSpan Maximum { get; } = TimeSpan.FromHours(12);

    /// <summary>Gets the lifetime of a token for media of the given duration.</summary>
    /// <param name="durationMs">The duration in milliseconds, or <see langword="null"/> when it is not known (not probed).</param>
    /// <returns>
    /// The duration plus <see cref="Margin"/>, clamped to <see cref="Minimum"/> … <see cref="Maximum"/>; <see cref="Maximum"/>
    /// for an unknown or negative duration, because a URL that dies mid-film is worse than a long one.
    /// </returns>
    public static TimeSpan For(long? durationMs)
    {
        if (durationMs is not { } duration || duration < 0 || duration >= Maximum.TotalMilliseconds)
        {
            return Maximum;
        }

        var lifetime = TimeSpan.FromMilliseconds(duration) + Margin;
        return lifetime < Minimum ? Minimum : lifetime > Maximum ? Maximum : lifetime;
    }
}
