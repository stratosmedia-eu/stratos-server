// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Accounts;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The rule for a request without a profile (CAPI-10) on every provider. It has a database of its own: it counts every account,
/// so accounts that other visibility tests leave behind would change the answer.
/// </summary>
/// <param name="database">The database of the test class.</param>
public abstract class AnonymousLibraryAccessContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>
    /// Verifies the anonymous rule (CAPI-10): a library is open to every account only while no account is limited away from it;
    /// an account that was given it, or that sees every library, does not close it, and an unknown library is never open.
    /// </summary>
    [Fact]
    public async Task CanEveryAccountSeeLibrary_LimitedAccountWithoutIt_IsClosedUntilGiven()
    {
        // Arrange
        var library = await SeedLibraryAsync();
        var policy = await GetAsync<IContentAccessPolicy>();
        await SeedAccountAsync(hasAllLibraries: true);

        // Act and assert
        (await policy.CanEveryAccountSeeLibraryAsync(library.Id, Cancel)).Should().BeTrue();
        (await policy.CanEveryAccountSeeLibraryAsync(Guid.CreateVersion7(), Cancel)).Should().BeFalse();
        var guest = await SeedAccountAsync(hasAllLibraries: false);
        (await policy.CanEveryAccountSeeLibraryAsync(library.Id, Cancel)).Should().BeFalse();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(guest.Id, [library.Id], Cancel);
        (await policy.CanEveryAccountSeeLibraryAsync(library.Id, Cancel)).Should().BeTrue();
    }
}
