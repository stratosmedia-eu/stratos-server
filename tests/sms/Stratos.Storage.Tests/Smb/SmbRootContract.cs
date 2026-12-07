// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Smb;

/// <summary>
/// What the SMB provider does with locations around a share that works: a folder of the share as the root,
/// a folder or a share that does not exist. It runs against any share, a real one included.
/// </summary>
/// <param name="fixture">The provider and a root on a share that can be read.</param>
public abstract class SmbRootContract(StorageContractFixture fixture)
{
    /// <summary>Verifies that a folder of the share can be the root, and that paths are then relative to that folder.</summary>
    [Fact]
    public async Task ListAsync_RootIsAFolderOfTheShare_ReturnsPathsRelativeToThatFolder()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var top = (await fixture.Provider.ListAsync(root, StoragePath.Root, cancellationToken)).Value;
        var folder = top.FirstOrDefault(entry => entry.IsDirectory);
        Assert.SkipWhen(folder is null, "The root holds no folder.");
        var expected = (await fixture.Provider.ListAsync(root, folder!.Path, cancellationToken)).Value;
        var folderRoot = root with { Location = $"{root.Location.TrimEnd('/')}/{Uri.EscapeDataString(folder.Name)}" };

        // Act
        var listed = await fixture.Provider.ListAsync(folderRoot, StoragePath.Root, cancellationToken);
        var stat = await fixture.Provider.StatAsync(folderRoot, StoragePath.Root, cancellationToken);

        // Assert
        listed.IsSuccess.Should().BeTrue();
        listed.Value.Should().Equal(expected.Select(entry => entry with { Path = entry.Name }));
        stat.Value.Should().Be(folder with { Path = StoragePath.Root });
    }

    /// <summary>
    /// Verifies that a root whose folder is missing on a share that answers is offline, not "not found" and
    /// not empty: a renamed folder must not look like a library without files.
    /// </summary>
    [Fact]
    public async Task AllOperations_FolderOfTheRootIsMissing_ReturnOffline()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var missing = root with { Location = $"{root.Location.TrimEnd('/')}/missing-{Guid.NewGuid():N}" };

        // Act
        var list = await fixture.Provider.ListAsync(missing, StoragePath.Root, cancellationToken);
        var stat = await fixture.Provider.StatAsync(missing, StoragePath.Root, cancellationToken);
        var open = await fixture.Provider.OpenReadAsync(missing, "folder/film.mkv", cancellationToken);

        // Assert
        StorageErrors.IsOffline(list.Error).Should().BeTrue();
        StorageErrors.IsOffline(stat.Error).Should().BeTrue();
        StorageErrors.IsOffline(open.Error).Should().BeTrue();
    }

    /// <summary>Verifies that a share that does not exist on a server that answers is offline.</summary>
    [Fact]
    public async Task ListAsync_ShareDoesNotExist_ReturnsOffline()
    {
        // Arrange
        var root = fixture.GetRoot();
        var address = new Uri(root.Location);
        var missing = root with { Location = $"smb://{address.Authority}/missing-{Guid.NewGuid():N}" };

        // Act
        var result = await fixture.Provider.ListAsync(missing, StoragePath.Root, TestContext.Current.CancellationToken);

        // Assert
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
    }

    /// <summary>Verifies that many operations at once each get a connection of their own and all succeed.</summary>
    [Fact]
    public async Task StatAsync_ManyAtOnce_AllSucceed()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var entries = (await fixture.Provider.ListAsync(root, StoragePath.Root, cancellationToken)).Value;

        // Act
        var stats = await Task.WhenAll(Enumerable.Range(0, 24).Select(index =>
            fixture.Provider.StatAsync(root, entries[index % entries.Count].Path, cancellationToken)));

        // Assert
        stats.Should().OnlyContain(stat => stat.IsSuccess);
        stats.Select(stat => stat.Value).Should().Equal(Enumerable.Range(0, 24).Select(index => entries[index % entries.Count]));
    }
}
