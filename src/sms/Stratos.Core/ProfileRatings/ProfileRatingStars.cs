// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.ProfileRatings;

/// <summary>The star scale of a profile's rating (VID-08.5a): 0.5 to 5.0 in half steps, stored as halves 1 to 10.</summary>
public static class ProfileRatingStars
{
    /// <summary>Converts stars to the stored halves, when the stars are on the scale.</summary>
    /// <param name="stars">The stars, for example <c>3.5</c>.</param>
    /// <param name="halves">The stored value (1 to 10), when the stars are valid.</param>
    /// <returns><c>true</c> when the stars are a half step between 0.5 and 5.0.</returns>
    public static bool TryToHalves(double stars, out int halves)
    {
        var doubled = stars * 2;
        if (!double.IsFinite(stars) || stars < 0.5 || stars > 5 || doubled != Math.Floor(doubled))
        {
            halves = 0;
            return false;
        }

        halves = (int)doubled;
        return true;
    }

    /// <summary>Converts the stored halves back to stars.</summary>
    /// <param name="halves">The stored value, 1 to 10.</param>
    /// <returns>The stars, for example <c>3.5</c>.</returns>
    public static double ToStars(int halves) => halves / 2.0;
}
