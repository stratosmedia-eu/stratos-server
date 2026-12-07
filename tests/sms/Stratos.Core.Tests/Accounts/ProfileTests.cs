// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;

namespace Stratos.Core.Tests.Accounts;

/// <summary>Tests for the rules of <see cref="Profile"/>.</summary>
public sealed class ProfileTests
{
    /// <summary>Verifies that a profile with only the required values is an unrestricted viewer without a PIN.</summary>
    [Fact]
    public void Create_RequiredValuesOnly_UsesDefaults()
    {
        // Arrange
        var id = Samples.NewId();
        var householdProfileId = Samples.NewId();

        // Act
        var profile = Profile.Create(id, householdProfileId, "  Mia ", Samples.Now).Value;

        // Assert
        profile.Id.Should().Be(id);
        profile.HouseholdProfileId.Should().Be(householdProfileId);
        profile.Name.Should().Be("Mia");
        profile.PinHash.Should().BeNull();
        profile.IsAccountAdmin.Should().BeFalse();
        profile.IsKid.Should().BeFalse();
        profile.RatingGroupId.Should().BeNull();
        profile.CreatedAt.Should().Be(Samples.Now);
        profile.UpdatedAt.Should().Be(Samples.Now);
    }

    /// <summary>Verifies that every optional value is kept and that timestamps are stored in UTC.</summary>
    [Fact]
    public void Create_AllValues_KeepsThem()
    {
        // Arrange
        var ratingGroupId = Samples.NewId();
        var created = new DateTimeOffset(2026, 10, 10, 14, 0, 0, TimeSpan.FromHours(2));

        // Act
        var profile = Profile.Create(
            Samples.NewId(),
            Samples.NewId(),
            "Mia",
            created,
            pinHash: "hash",
            isKid: true,
            ratingGroupId: ratingGroupId,
            updatedAt: created.AddDays(1),
            pinKey: "key").Value;

        // Assert
        profile.PinHash.Should().Be("hash");
        profile.PinKey.Should().Be("key");
        profile.IsKid.Should().BeTrue();
        profile.RatingGroupId.Should().Be(ratingGroupId);
        profile.CreatedAt.Offset.Should().Be(TimeSpan.Zero);
        profile.UpdatedAt.Should().Be(created.AddDays(1));
    }

    /// <summary>Verifies that a profile needs a real name within the length limit.</summary>
    /// <param name="name">A missing, blank, malformed, or over-long name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("Mi\ta")]
    [InlineData("123456789012345678901234567890123456789012345678901")]
    public void Create_InvalidName_ReturnsNameInvalid(string? name)
    {
        // Act
        var result = Profile.Create(Samples.NewId(), Samples.NewId(), name, Samples.Now);

        // Assert
        result.Error.Should().Be(ProfileErrors.NameInvalid);
    }

    /// <summary>Verifies that a short language tag is kept, and that no language means "follow the server".</summary>
    /// <param name="language">A valid tag, or <c>null</c>.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("hr")]
    [InlineData("en-GB")]
    [InlineData("zh-Hant")]
    [InlineData("fil")]
    public void Create_ValidLanguage_IsKept(string? language)
    {
        // Act
        var result = Profile.Create(Samples.NewId(), Samples.NewId(), "Ana", Samples.Now, language: language);

        // Assert
        result.Value.Language.Should().Be(language);
    }

    /// <summary>Verifies that anything that is not a short language tag is refused.</summary>
    /// <param name="language">A malformed tag.</param>
    [Theory]
    [InlineData("")]
    [InlineData("h")]
    [InlineData("HR")]
    [InlineData("english")]
    [InlineData("en_GB")]
    [InlineData("en-")]
    [InlineData("en-G")]
    [InlineData("hr; DROP TABLE profiles")]
    [InlineData("xx-123456789")]
    public void Create_InvalidLanguage_ReturnsLanguageInvalid(string language)
    {
        // Act
        var result = Profile.Create(Samples.NewId(), Samples.NewId(), "Ana", Samples.Now, language: language);

        // Assert
        result.Error.Should().Be(ProfileErrors.LanguageInvalid);
    }

    /// <summary>Verifies that a kids profile can never manage the account.</summary>
    [Fact]
    public void Create_KidAsAccountAdmin_ReturnsKidCannotBeAdmin()
    {
        // Act
        var result = Profile.Create(Samples.NewId(), Samples.NewId(), "Mia", Samples.Now, isAccountAdmin: true, isKid: true);

        // Assert
        result.Error.Should().Be(ProfileErrors.KidCannotBeAdmin);
    }

    /// <summary>Verifies that values only the server supplies are checked with exceptions.</summary>
    [Fact]
    public void Create_ServerSuppliedValuesInvalid_Throws()
    {
        // Act
        var emptyId = () => Profile.Create(Guid.Empty, Samples.NewId(), "Mia", Samples.Now);
        var emptyHouseholdId = () => Profile.Create(Samples.NewId(), Guid.Empty, "Mia", Samples.Now);
        var emptyGroup = () => Profile.Create(Samples.NewId(), Samples.NewId(), "Mia", Samples.Now, ratingGroupId: Guid.Empty);
        var blankPin = () => Profile.Create(Samples.NewId(), Samples.NewId(), "Mia", Samples.Now, pinHash: " ", pinKey: "key");
        var pinWithoutKey = () => Profile.Create(Samples.NewId(), Samples.NewId(), "Mia", Samples.Now, pinHash: "hash");
        var blankKey = () => Profile.Create(Samples.NewId(), Samples.NewId(), "Mia", Samples.Now, pinKey: " ");
        var updatedBeforeCreated = () => Profile.Create(Samples.NewId(), Samples.NewId(), "Mia", Samples.Now, updatedAt: Samples.Now.AddSeconds(-1));

        // Assert
        emptyId.Should().Throw<ArgumentException>().WithParameterName("id");
        emptyHouseholdId.Should().Throw<ArgumentException>().WithParameterName("householdProfileId");
        emptyGroup.Should().Throw<ArgumentException>().WithParameterName("ratingGroupId");
        blankPin.Should().Throw<ArgumentException>().WithParameterName("pinHash");
        pinWithoutKey.Should().Throw<ArgumentException>().WithParameterName("pinKey");
        blankKey.Should().Throw<ArgumentException>().WithParameterName("pinKey");
        updatedBeforeCreated.Should().Throw<ArgumentException>().WithParameterName("updatedAt");
    }
}
