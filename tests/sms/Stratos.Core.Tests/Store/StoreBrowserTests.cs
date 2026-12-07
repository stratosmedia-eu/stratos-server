// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Store;
using Stratos.Sdk;
using Stratos.Sdk.Store;

namespace Stratos.Core.Tests.Store;

/// <summary>
/// Tests how one store's catalog becomes its listings (ORB-03, D-05): the newest usable version, installed versions and
/// updates only from the store a package came from, and the filters inside the tab.
/// </summary>
public sealed class StoreBrowserTests
{
    private static readonly Guid _storeA = Guid.CreateVersion7();
    private static readonly Guid _storeB = Guid.CreateVersion7();

    /// <summary>
    /// Verifies the store of origin: a package installed from store A shows as installed with an update in A, while the
    /// package with the same identifier in store B is not installed and has no update there.
    /// </summary>
    [Fact]
    public void Listings_SameIdInTwoStores_UpdatesOnlyFromTheStoreOfOrigin()
    {
        // Arrange
        var catalog = Index(Entry("chess", "1.2.0"));
        InstalledPackage[] installed = [new(PackageKind.App, "chess", "1.0.0", _storeA)];

        // Act
        var inA = StoreBrowser.Listings(catalog, _storeA, installed, "1.0.0", PackageFilter.None);
        var inB = StoreBrowser.Listings(catalog, _storeB, installed, "1.0.0", PackageFilter.None);

        // Assert
        inA.Should().ContainSingle().Which.Should().Match<PackageListingDto>(listing => listing.InstalledVersion == "1.0.0" && listing.HasUpdate);
        inB.Should().ContainSingle().Which.Should().Match<PackageListingDto>(listing => listing.InstalledVersion == null && !listing.HasUpdate);
    }

    /// <summary>Verifies that the newest version wins, but never one that needs a newer server than this one.</summary>
    [Fact]
    public void Listings_SeveralVersions_NewestTheServerCanUse()
    {
        // Arrange
        var catalog = Index(Entry("chess", "1.0.0"), Entry("chess", "1.10.0"), Entry("chess", "2.0.0", minServer: "9.0.0"), Entry("chess", "1.2.0"));

        // Act
        var listings = StoreBrowser.Listings(catalog, _storeA, [], "1.0.0", PackageFilter.None);

        // Assert
        listings.Should().ContainSingle().Which.Version.Should().Be("1.10.0");
    }

    /// <summary>Verifies each filter of a tab.</summary>
    [Fact]
    public void Listings_Filters_KeepOnlyWhatTheyName()
    {
        // Arrange
        var catalog = Index(
            Entry("chess", "1.1.0", kind: PackageKind.App, category: "games"),
            Entry("tmdb_extra", "1.0.0", kind: PackageKind.Plugin, mediaType: MediaType.Video, category: "metadata"),
            Entry("lyrics", "1.0.0", kind: PackageKind.Plugin, mediaType: MediaType.Music, category: "metadata"));
        InstalledPackage[] installed = [new(PackageKind.App, "chess", "1.0.0", _storeA), new(PackageKind.Plugin, "lyrics", "1.0.0", _storeA)];
        string[] Ids(PackageFilter filter) => [.. StoreBrowser.Listings(catalog, _storeA, installed, "1.0.0", filter).Select(listing => listing.Id)];

        // Act + Assert
        Ids(new PackageFilter(Kind: PackageKind.App)).Should().Equal("chess");
        Ids(new PackageFilter(Kind: PackageKind.Plugin)).Should().Equal("lyrics", "tmdb_extra");
        Ids(new PackageFilter(MediaType: MediaType.Video)).Should().Equal("tmdb_extra");
        Ids(new PackageFilter(Category: "metadata")).Should().Equal("lyrics", "tmdb_extra");
        Ids(new PackageFilter(Installed: true)).Should().Equal("chess", "lyrics");
        Ids(new PackageFilter(Installed: false)).Should().Equal("tmdb_extra");
        Ids(new PackageFilter(HasUpdate: true)).Should().Equal("chess");
    }

    private static CatalogIndexDto Index(params CatalogEntryDto[] entries) =>
        new(1, Samples.Now.AddHours(-1), Samples.Now.AddDays(7), entries);

    private static CatalogEntryDto Entry(
        string id, string version, PackageKind kind = PackageKind.App, string minServer = "1.0.0", MediaType? mediaType = null, string? category = null) =>
        new(id, kind, id, version, minServer, $"packages/{id}-{version}.zip", 100, new string('a', 64), mediaType, category);
}
