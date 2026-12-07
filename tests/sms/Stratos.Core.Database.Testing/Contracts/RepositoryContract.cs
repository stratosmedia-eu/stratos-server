// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// What the repository and query contract suites have in common: the services the provider registers over the
/// test class's own database, and helpers that store test data through those services.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class RepositoryContract(TestDatabase database)
{
    /// <summary>Gets the token of the running test.</summary>
    protected static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Resolves a service the provider registers.</summary>
    /// <typeparam name="T">The service type.</typeparam>
    /// <returns>The service.</returns>
    protected async Task<T> GetAsync<T>()
        where T : notnull =>
        (await database.GetServicesAsync(Cancel)).GetRequiredService<T>();

    /// <summary>Opens a plain connection to the test database, for checks that look at the tables themselves.</summary>
    /// <returns>The open connection.</returns>
    protected Task<DbConnection> OpenConnectionAsync() => database.OpenConnectionAsync(Cancel);

    /// <summary>Stores a new library.</summary>
    /// <param name="rootCount">How many roots it gets.</param>
    /// <param name="name">Its name; random when omitted.</param>
    /// <param name="content">What the library holds.</param>
    /// <returns>The stored library.</returns>
    protected async Task<Library> SeedLibraryAsync(int rootCount = 1, string? name = null, LibraryContent content = LibraryContent.Films)
    {
        var library = TestDataFactory.CreateLibrary(rootCount, name: name, content: content);
        var result = await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel);
        result.IsSuccess.Should().BeTrue();
        return library;
    }

    /// <summary>Stores a new item.</summary>
    /// <param name="libraryId">The library of the item.</param>
    /// <param name="rootId">The root the item lies in, if any.</param>
    /// <param name="parentId">The parent item, if any.</param>
    /// <param name="title">The title; random when omitted.</param>
    /// <param name="withRating">Whether the item carries a content rating.</param>
    /// <returns>The stored item.</returns>
    protected async Task<MediaItem> SeedItemAsync(Guid libraryId, Guid? rootId = null, Guid? parentId = null, string? title = null, bool withRating = false)
    {
        var item = TestDataFactory.CreateMediaItem(libraryId, rootId, parentId, withRating, title);
        var result = await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel);
        result.IsSuccess.Should().BeTrue();
        return item;
    }

    /// <summary>Stores a new account.</summary>
    /// <param name="extraProfiles">How many profiles besides the admin profile it gets.</param>
    /// <param name="ratingCountry">Its rating country, if any.</param>
    /// <param name="hasAllLibraries">Whether it sees every library.</param>
    /// <returns>The stored account.</returns>
    protected async Task<Account> SeedAccountAsync(int extraProfiles = 0, string? ratingCountry = null, bool hasAllLibraries = true)
    {
        var account = TestDataFactory.CreateAccount(extraProfiles, ratingCountry, hasAllLibraries);
        var result = await (await GetAsync<IAccountRepository>()).AddAsync(account, Cancel);
        result.IsSuccess.Should().BeTrue();
        return account;
    }
}
