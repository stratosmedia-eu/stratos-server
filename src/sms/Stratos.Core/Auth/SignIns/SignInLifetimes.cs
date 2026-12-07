// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SignIns;

/// <summary>How long sign-ins and their refresh tokens live (DECISIONS.md D-16).</summary>
public static class SignInLifetimes
{
    /// <summary>Gets how long one refresh token works before it has to be used.</summary>
    public static TimeSpan RefreshToken { get; } = TimeSpan.FromDays(30);

    /// <summary>Gets the absolute end of a native sign-in, counted from the sign-in, however often it refreshes.</summary>
    public static TimeSpan NativeMaximum { get; } = TimeSpan.FromDays(180);

    /// <summary>
    /// Gets how long a refresh token that was just exchanged may be shown again and get a fresh successor. A client that
    /// lost the answer to its refresh retries within this; after it, showing the old token again counts as theft.
    /// </summary>
    public static TimeSpan RotationGrace { get; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets how long the server remembers that a sign-in ended, so that its access tokens stop working at once: the
    /// access-token lifetime (15 minutes) plus the clock skew it allows.
    /// </summary>
    public static TimeSpan RevocationMemory { get; } = TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(30);

    /// <summary>Gets how long a Jellyfin-compatible sign-in lives without being used; every use extends it (DECISIONS.md D-16).</summary>
    public static TimeSpan CompatSliding { get; } = TimeSpan.FromDays(30);

    /// <summary>Gets how often a used compatible sign-in writes its extension: at most once in this time, not on every request.</summary>
    public static TimeSpan CompatTouchInterval { get; } = TimeSpan.FromHours(1);
}
