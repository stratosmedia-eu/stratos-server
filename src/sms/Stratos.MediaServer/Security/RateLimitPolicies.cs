// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Security;

/// <summary>The names of the rate-limit policies. Attach one to an endpoint with <c>RequireRateLimiting</c>.</summary>
internal static class RateLimitPolicies
{
    /// <summary>For sign-in, token refresh, and every other endpoint that checks a secret (<c>/api/v1/auth/*</c>).</summary>
    public const string Auth = "auth";

    /// <summary>
    /// For a TV polling its device sign-in (<c>/api/v1/auth/device/token</c>, AUTH-07): generous, since a TV polls every
    /// five seconds and several TVs may share one address, but it stops a flood of guessed device codes from one address.
    /// </summary>
    public const string DevicePoll = "device-poll";
}
