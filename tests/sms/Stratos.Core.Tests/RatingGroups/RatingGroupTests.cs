// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.RatingGroups;
using Stratos.Sdk.RatingGroups;

namespace Stratos.Core.Tests.RatingGroups;

/// <summary>Tests for the rules of <see cref="RatingGroup"/>.</summary>
public sealed class RatingGroupTests
{
    /// <summary>Verifies that a group with only a name hides unrated items, has no cap and no blocked library, and trims the name.</summary>
    [Fact]
    public void Create_NameOnly_UsesDefaults()
    {
        // Arrange
        var id = Samples.NewId();
        var account = Samples.NewId();

        // Act
        var group = RatingGroup.Create(id, account, "  Kids ", null, null, null, Samples.Now).Value;

        // Assert
        group.Name.Should().Be("Kids");
        group.MaxMinAge.Should().BeNull();
        group.UnratedPolicy.Should().Be(UnratedPolicies.Hide);
        group.BlockedLibraryIds.Should().BeEmpty();
        group.ProfileIds.Should().BeEmpty();
        group.UpdatedAt.Should().Be(Samples.Now);
    }

    /// <summary>Verifies that the ends of the years scale (0 and 21) are accepted.</summary>
    /// <param name="age">The cap in years.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void Create_CapAtTheEndsOfTheScale_IsAccepted(int age) =>
        RatingGroup.Create(Samples.NewId(), Samples.NewId(), "Kids", age, UnratedPolicies.Allow, null, Samples.Now).IsSuccess.Should().BeTrue();

    /// <summary>Verifies that a cap outside the years scale is refused with its own error.</summary>
    /// <param name="age">The cap in years.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(22)]
    public void Create_CapOutsideTheScale_ReturnsMaxMinAgeInvalid(int age) =>
        RatingGroup.Create(Samples.NewId(), Samples.NewId(), "Kids", age, null, null, Samples.Now).Error.Should().Be(RatingGroupErrors.MaxMinAgeInvalid);

    /// <summary>Verifies that an empty, blank, over-long, or control-character name is refused.</summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("Ki\tds")]
    public void Create_BadName_ReturnsNameInvalid(string? name) =>
        RatingGroup.Create(Samples.NewId(), Samples.NewId(), name, 12, null, null, Samples.Now).Error.Should().Be(RatingGroupErrors.NameInvalid);

    /// <summary>Verifies that a name over the limit is refused, and one at the limit is accepted.</summary>
    [Fact]
    public void Create_NameLength_StopsAtTheLimit()
    {
        // Arrange
        var atLimit = new string('a', RatingGroup.MaxNameLength);

        // Act
        var accepted = RatingGroup.Create(Samples.NewId(), Samples.NewId(), atLimit, null, null, null, Samples.Now);
        var refused = RatingGroup.Create(Samples.NewId(), Samples.NewId(), atLimit + "a", null, null, null, Samples.Now);

        // Assert
        accepted.IsSuccess.Should().BeTrue();
        refused.Error.Should().Be(RatingGroupErrors.NameInvalid);
    }

    /// <summary>Verifies that only <c>hide</c> and <c>allow</c> are policies.</summary>
    [Fact]
    public void Create_UnknownPolicy_ReturnsUnratedPolicyInvalid() =>
        RatingGroup.Create(Samples.NewId(), Samples.NewId(), "Kids", 12, "Hide", null, Samples.Now).Error.Should().Be(RatingGroupErrors.UnratedPolicyInvalid);

    /// <summary>Verifies that a library or profile listed twice is kept once.</summary>
    [Fact]
    public void Create_DuplicateIds_AreKeptOnce()
    {
        // Arrange
        var library = Samples.NewId();
        var profile = Samples.NewId();

        // Act
        var group = RatingGroup.Create(Samples.NewId(), Samples.NewId(), "Kids", 12, null, [library, library], Samples.Now, null, [profile, profile]).Value;

        // Assert
        group.BlockedLibraryIds.Should().Equal(library);
        group.ProfileIds.Should().Equal(profile);
    }
}
