// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing;

namespace Stratos.Core.Database.Tests;

/// <summary>Checks that the factory builds entities the domain accepts, and builds a fresh one each time.</summary>
public sealed class TestDataFactoryTests
{
    /// <summary>Verifies that every factory method returns a valid entity (a <c>Create</c> failure would throw).</summary>
    [Fact]
    public void Create_EveryEntity_ReturnsValidEntities()
    {
        // Arrange
        var library = TestDataFactory.CreateLibrary(rootCount: 2);

        // Act
        var item = TestDataFactory.CreateMediaItem(library.Id, library.Roots[0].Id, withRating: true);
        var account = TestDataFactory.CreateAccount(extraProfiles: 2);
        var state = TestDataFactory.CreatePlaybackState(account.Profiles[0].Id, item.Id);

        // Assert
        library.Roots.Should().HaveCount(2);
        item.Ratings.Should().ContainSingle();
        item.Path.Should().NotBeNullOrEmpty();
        account.Profiles.Should().HaveCount(3);
        state.MediaItemId.Should().Be(item.Id);
        TestDataFactory.CreateMediaStream(1).Index.Should().Be(1);
    }

    /// <summary>Verifies that unique-constrained values (names, emails, locations) differ between calls.</summary>
    [Fact]
    public void Create_CalledTwice_ReturnsDifferentUniqueValues()
    {
        // Act
        var first = TestDataFactory.CreateAccount();
        var second = TestDataFactory.CreateAccount();

        // Assert
        first.Id.Should().NotBe(second.Id);
        first.Email.Should().NotBe(second.Email);
        TestDataFactory.CreateLibrary().Name.Should().NotBe(TestDataFactory.CreateLibrary().Name);
    }
}
