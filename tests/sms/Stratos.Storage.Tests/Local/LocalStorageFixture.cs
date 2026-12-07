// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Local;
using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Local;

/// <summary>
/// A class fixture: <see cref="SeededTree"/> in a folder of the temp directory, read by the
/// <see cref="LocalStorageProvider"/>. The folder is deleted with the fixture.
/// </summary>
public sealed class LocalStorageFixture : StorageContractFixture, IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"stratos-storage-{Guid.NewGuid():N}");

    /// <summary>Creates the folder and writes the seeded tree into it.</summary>
    public LocalStorageFixture() => SeededTree.WriteTo(RootDirectory);

    /// <inheritdoc/>
    public override IStorageProvider Provider { get; } = new LocalStorageProvider();

    /// <summary>Gets the folder of the file system that is the root.</summary>
    public string RootDirectory => Path.Combine(_directory, "root");

    /// <inheritdoc/>
    public override StorageRoot GetRoot() => new(StorageKind.Local, RootDirectory);

    /// <inheritdoc/>
    public override StorageRoot GetUnreachableRoot() => new(StorageKind.Local, Path.Combine(_directory, "not-mounted"));

    /// <summary>Creates a new, empty folder next to the root, for a test that changes what it reads.</summary>
    /// <returns>The path of the folder.</returns>
    public string CreateDirectory()
    {
        var directory = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>Deletes the folder.</summary>
    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
