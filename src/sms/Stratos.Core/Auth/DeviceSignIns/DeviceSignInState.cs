// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.DeviceSignIns;

/// <summary>The states a device sign-in request can be in when the device polls (AUTH-07, RFC 8628 section 3.5).</summary>
public enum DeviceSignInState
{
    /// <summary>Nobody has answered yet.</summary>
    Pending,

    /// <summary>The device polled before its interval was over.</summary>
    SlowDown,

    /// <summary>The request was refused.</summary>
    Denied,

    /// <summary>The request expired, was used already, or never existed.</summary>
    Expired,

    /// <summary>The request was approved; this poll took it, so no later poll finds it.</summary>
    Approved,
}
