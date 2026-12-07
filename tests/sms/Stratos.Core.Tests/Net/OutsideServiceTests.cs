// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Net;

namespace Stratos.Core.Tests.Net;

/// <summary>Tests the host-name helpers of <see cref="OutsideService"/>.</summary>
public sealed class OutsideServiceTests
{
    /// <summary>Verifies that hosts come out of absolute addresses, once each, and that empty or relative addresses are skipped.</summary>
    [Fact]
    public void HostsOf_AddressesWithDuplicatesAndJunk_ReturnsDistinctHosts()
    {
        // Act
        var hosts = OutsideService.HostsOf("https://api.themoviedb.org/3/", "https://image.tmdb.org/t/p/", "https://API.themoviedb.org/other", null, "", "/relative");

        // Assert
        hosts.Should().Equal("api.themoviedb.org", "image.tmdb.org");
    }
}
