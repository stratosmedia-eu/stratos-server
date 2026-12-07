// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Local;
using Stratos.Storage.Smb;

namespace Stratos.Storage.Tests.Space;

/// <summary>Tests for the space readers of the storage places list (LIB-10).</summary>
public sealed class LocalStorageSpaceProviderTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-space-{Guid.NewGuid():N}");

    /// <summary>Creates the folder the test reads the space of.</summary>
    public LocalStorageSpaceProviderTests() => Directory.CreateDirectory(_folder);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that a local folder reports the free and total space of its volume.</summary>
    [Fact]
    public async Task GetSpaceAsync_LocalFolder_ReportsItsVolume()
    {
        // Arrange
        var provider = new LocalStorageSpaceProvider();

        // Act
        var result = await provider.GetSpaceAsync(new StorageRoot(StorageKind.Local, _folder), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.TotalBytes.Should().BeGreaterThan(0);
        result.Value.FreeBytes.Should().BeGreaterThanOrEqualTo(0).And.BeLessThanOrEqualTo(result.Value.TotalBytes);
    }

    /// <summary>Verifies that the SMB reader says the space is unknown rather than reporting a guess (LIB-10).</summary>
    [Fact]
    public async Task GetSpaceAsync_SmbShare_SaysTheSpaceIsUnknown()
    {
        // Arrange
        var provider = new SmbStorageSpaceProvider();

        // Act
        var result = await provider.GetSpaceAsync(new StorageRoot(StorageKind.Smb, "//nas/media"), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be(StorageErrors.SpaceUnavailableCode);
    }
}
