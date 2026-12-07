// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Storage;

namespace Stratos.Storage.Tests;

/// <summary>Tests for <see cref="StorageServiceCollectionExtensions"/>.</summary>
public sealed class StorageServiceCollectionExtensionsTests
{
    /// <summary>Verifies that one provider per kind is registered, also when the registration runs twice.</summary>
    [Fact]
    public void AddStratosStorage_CalledTwice_RegistersOneProviderPerKind()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddStratosStorage().AddStratosStorage();
        using var provider = services.BuildServiceProvider();
        var kinds = provider.GetServices<IStorageProvider>().Select(storage => storage.Kind).ToArray();

        // Assert
        kinds.Should().BeEquivalentTo([Sdk.Libraries.StorageKind.Local, Sdk.Libraries.StorageKind.Smb]);
    }

    /// <summary>Verifies that the reader and the writer of each kind of root are one object, as the SMB pool needs.</summary>
    [Fact]
    public void AddStratosStorage_Built_ReaderAndWriterAreTheSameInstance()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddStratosStorage();
        using var provider = services.BuildServiceProvider();

        // Act
        var readers = provider.GetServices<IStorageProvider>().ToArray();
        var writers = provider.GetServices<IStorageWriter>().ToArray();

        // Assert
        foreach (var writer in writers)
        {
            readers.Single(reader => reader.Kind == writer.Kind).Should().BeSameAs(writer);
        }

        writers.Should().HaveCount(2);
    }
}
