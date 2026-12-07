// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Realtime;

namespace Stratos.MediaServer.Tests.Realtime;

/// <summary>Tests for <see cref="HubGroups"/>.</summary>
public sealed class HubGroupsTests
{
    /// <summary>
    /// Verifies ADMNET-01h.2: a library event goes to the library's group and to the admin group, which is why that group stays.
    /// </summary>
    [Fact]
    public void ForLibraryEvent_AnyLibrary_NamesLibraryAndAdminsButNotAdminEvents()
    {
        // Arrange
        var libraryId = Guid.CreateVersion7();

        // Act
        var groups = HubGroups.ForLibraryEvent(libraryId);

        // Assert
        groups.Should().BeEquivalentTo([HubGroups.Library(libraryId), HubGroups.Admins]);
        groups.Should().NotContain(HubGroups.AdminEvents);
    }
}
