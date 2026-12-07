// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Storage;

/// <summary>Tests for <see cref="StorageErrors"/> and <see cref="StorageRoot"/>.</summary>
public sealed class StorageErrorsTests
{
    /// <summary>Verifies that offline errors are recognized whatever their reason, and that no other storage error is.</summary>
    [Fact]
    public void IsOffline_OfflineAndOtherErrors_RecognizesOnlyOffline()
    {
        // Arrange
        var offline = StorageErrors.Offline("The host did not answer.");

        // Act
        var forOffline = StorageErrors.IsOffline(offline);
        var forNotFound = StorageErrors.IsOffline(StorageErrors.NotFound);

        // Assert
        forOffline.Should().BeTrue();
        forNotFound.Should().BeFalse();
        offline.Message.Should().EndWith("The host did not answer.");
    }

    /// <summary>Verifies that the storage view of a library root has its kind and location.</summary>
    [Fact]
    public void From_LibraryRoot_CopiesKindAndLocation()
    {
        // Arrange
        var libraryRoot = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Smb, "smb://nas/media/Movies").Value;

        // Act
        var root = StorageRoot.From(libraryRoot);

        // Assert
        root.Should().Be(new StorageRoot(StorageKind.Smb, "smb://nas/media/Movies"));
    }
}
