// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Auth.SignIns;

/// <summary>The errors of sign-ins and devices. Codes start with <c>signIn.</c>.</summary>
public static class SignInErrors
{
    /// <summary>Gets the error for device details a client sent that are missing, too long, or contain control characters.</summary>
    public static Error DeviceInvalid { get; } = Error.Validation(
        "signIn.deviceInvalid",
        $"A device has an ID, and a name, client, and client version of 1 to {Device.MaxTextLength} characters each.");
}
