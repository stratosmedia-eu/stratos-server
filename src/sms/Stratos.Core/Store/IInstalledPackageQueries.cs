// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Store;

/// <summary>What is installed from Orbit, with each package's store of origin.</summary>
public interface IInstalledPackageQueries
{
    /// <summary>Lists the installed packages (today the apps; external plugins arrive with ORB-02).</summary>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The installed packages.</returns>
    Task<IReadOnlyList<InstalledPackage>> ListAsync(CancellationToken cancellationToken = default);
}
