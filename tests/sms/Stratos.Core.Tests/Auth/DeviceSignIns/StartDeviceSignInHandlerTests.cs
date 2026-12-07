// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Auth.DeviceSignIns;
using Stratos.Core.Auth.DeviceSignIns.Commands;
using Stratos.Core.Net;
using Stratos.Core.Tests.Plugins;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Tests.Auth.DeviceSignIns;

/// <summary>Tests that opening a device sign-in records where the device is, for the approver's information (GAPS #125).</summary>
public sealed class StartDeviceSignInHandlerTests
{
    /// <summary>
    /// Verifies that the waiting device is marked outside the home network exactly when the administration port's rule says
    /// the caller is not on it, and that opening the request succeeds either way.
    /// </summary>
    /// <param name="onAdminNetwork">What the rule answers for the caller.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Handle_CallerOutsideAdminNetwork_MarksWaitingDeviceOutside(bool onAdminNetwork)
    {
        // Arrange
        var requests = new DeviceSignInRequests(new ManualTimeProvider(new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero)));
        var network = Substitute.For<IAdminNetworkRule>();
        var caller = new CallerOrigin("203.0.113.7", true);
        network.IsAdminNetwork(caller).Returns(onAdminNetwork);
        var handler = new StartDeviceSignInHandler(requests, network);
        var request = new DeviceSignInStartRequest(new DeviceInfoDto(Guid.CreateVersion7(), "Living room TV", "SMP", "1.0"));

        // Act
        var started = handler.Handle(request, caller);

        // Assert
        started.IsSuccess.Should().BeTrue();
        requests.Find(started.Value.UserCode)!.OutsideHomeNetwork.Should().Be(!onAdminNetwork);
    }
}
