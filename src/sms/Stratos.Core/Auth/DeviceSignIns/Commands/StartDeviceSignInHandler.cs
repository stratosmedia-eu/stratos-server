// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.SignIns;
using Stratos.Core.Net;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Auth.DeviceSignIns.Commands;

/// <summary>Opens a device sign-in for a TV (AUTH-07, DECISIONS.md D-42): the TV gets a user code to show and a device code to poll with.</summary>
/// <param name="requests">The waiting requests.</param>
/// <param name="network">The administration port's rule for the home network (D-37), to tell the approver when a device is outside it.</param>
public sealed class StartDeviceSignInHandler(DeviceSignInRequests requests, IAdminNetworkRule network)
{
    /// <summary>Checks the device and opens the request.</summary>
    /// <param name="request">The device that wants to sign in.</param>
    /// <param name="caller">Where the device asks from.</param>
    /// <returns>The codes, <see cref="SignInErrors.DeviceInvalid"/>, or <see cref="DeviceSignInErrors.TooManyRequests"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="caller"/> is <c>null</c>.</exception>
    public Result<DeviceSignInStart> Handle(DeviceSignInStartRequest? request, CallerOrigin caller)
    {
        ArgumentNullException.ThrowIfNull(caller);

        var device = request?.Device;
        return device is null
            || device.DeviceId == Guid.Empty
            || DomainRules.NormalizeText(device.Name, Device.MaxTextLength) is not { } name
            || DomainRules.NormalizeText(device.Client, Device.MaxTextLength) is not { } client
            || DomainRules.NormalizeText(device.ClientVersion, Device.MaxTextLength) is not { } version
                ? SignInErrors.DeviceInvalid
                : requests.Start(device.DeviceId, name, client, version, caller, !network.IsAdminNetwork(caller));
    }
}
