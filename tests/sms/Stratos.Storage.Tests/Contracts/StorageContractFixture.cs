// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;

namespace Stratos.Storage.Tests.Contracts;

/// <summary>
/// What one storage provider gives the contract suites: the provider, a root it can read, and a root it
/// cannot reach. Each provider's tests have one as a class fixture.
/// </summary>
public abstract class StorageContractFixture
{
    /// <summary>Gets the provider under test.</summary>
    public abstract IStorageProvider Provider { get; }

    /// <summary>Gets a root the provider can read. Skips the calling test when the storage is not available.</summary>
    /// <returns>The root. It holds at least one file with content.</returns>
    public abstract StorageRoot GetRoot();

    /// <summary>Gets a root of the provider's kind that cannot be reached. Skips the calling test when the storage is not available.</summary>
    /// <returns>The root.</returns>
    public abstract StorageRoot GetUnreachableRoot();
}
