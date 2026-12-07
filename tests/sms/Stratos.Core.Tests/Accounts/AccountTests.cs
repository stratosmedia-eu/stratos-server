// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Results;

namespace Stratos.Core.Tests.Accounts;

/// <summary>Tests for the rules of <see cref="Account"/>, including the ones that span its profiles.</summary>
public sealed class AccountTests
{
    /// <summary>Verifies that a valid account keeps its values, with e-mail in lower case and country in upper case.</summary>
    [Fact]
    public void Create_ValidValues_ReturnsAccount()
    {
        // Arrange
        var id = Samples.NewId();
        Profile[] profiles = [Samples.Profile("Ana"), Samples.Profile("Mia", isAccountAdmin: false)];

        // Act
        var account = Account.Create(id, "  Ana@Example.COM ", "hash", true, 4, "de", profiles, Samples.Now).Value;

        // Assert
        account.Id.Should().Be(id);
        account.Email.Should().Be("ana@example.com");
        account.PasswordHash.Should().Be("hash");
        account.IsServerAdmin.Should().BeTrue();
        account.MaxConcurrentStreams.Should().Be(4);
        account.RatingCountry.Should().Be("DE");
        account.Profiles.Should().Equal(profiles);
        account.CreatedAt.Should().Be(Samples.Now);
        account.UpdatedAt.Should().Be(Samples.Now);
    }

    /// <summary>Verifies that an account without its own rating country follows the server default.</summary>
    [Fact]
    public void Create_NoRatingCountry_KeepsNull()
    {
        // Act
        var account = Create(ratingCountry: null).Value;

        // Assert
        account.RatingCountry.Should().BeNull();
    }

    /// <summary>Verifies that the password hash never shows up in the text form of an account.</summary>
    [Fact]
    public void ToString_Always_DoesNotContainThePasswordHash()
    {
        // Arrange
        var account = Account.Create(Samples.NewId(), "ana@example.com", "argon2-secret-hash", false, 2, null, [Samples.Profile()], Samples.Now).Value;

        // Act
        var text = account.ToString();

        // Assert
        text.Should().NotContain("argon2-secret-hash");
    }

    /// <summary>Verifies that the e-mail address must look like one.</summary>
    /// <param name="email">A missing or malformed e-mail address.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ana")]
    [InlineData("@example.com")]
    [InlineData("ana@")]
    [InlineData("ana@@example.com")]
    [InlineData("ana@exa@mple.com")]
    [InlineData("ana smith@example.com")]
    public void Create_InvalidEmail_ReturnsEmailInvalid(string? email)
    {
        // Act
        var result = Create(email: email);

        // Assert
        result.Error.Should().Be(AccountErrors.EmailInvalid);
    }

    /// <summary>Verifies the length limit of an e-mail address.</summary>
    [Fact]
    public void Create_EmailOverLimit_ReturnsEmailInvalid()
    {
        // Arrange
        var email = new string('a', Account.MaxEmailLength) + "@example.com";

        // Act
        var result = Create(email: email);

        // Assert
        result.Error.Should().Be(AccountErrors.EmailInvalid);
    }

    /// <summary>Verifies the defaults of D-16: five streams unless the server admin says otherwise, 0 means no limit, and an account is a guest unless marked household.</summary>
    [Fact]
    public void Create_Defaults_FollowTheDecision()
    {
        Account.DefaultMaxConcurrentStreams.Should().Be(5);
        Account.UnlimitedStreams.Should().Be(0);
        Create().Value.IsHousehold.Should().BeFalse();
        Create(isHousehold: true).Value.IsHousehold.Should().BeTrue();
        Create(maxConcurrentStreams: Account.UnlimitedStreams).Value.MaxConcurrentStreams.Should().Be(0);
    }

    /// <summary>Verifies the range of the stream limit: 0 (no limit) up to the maximum pass, anything outside fails (D-16).</summary>
    /// <param name="maxConcurrentStreams">The limit to check.</param>
    /// <param name="isValid">Whether the limit is inside the range.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(Account.DefaultMaxConcurrentStreams, true)]
    [InlineData(Account.MaxConcurrentStreamsLimit, true)]
    [InlineData(Account.UnlimitedStreams, true)]
    [InlineData(-1, false)]
    [InlineData(Account.MaxConcurrentStreamsLimit + 1, false)]
    public void Create_StreamLimitAtBoundaries_AcceptsOnlyTheRange(int maxConcurrentStreams, bool isValid)
    {
        // Act
        var result = Create(maxConcurrentStreams: maxConcurrentStreams);

        // Assert
        result.IsSuccess.Should().Be(isValid);
        if (!isValid)
        {
            result.Error.Should().Be(AccountErrors.MaxConcurrentStreamsInvalid);
        }
    }

    /// <summary>Verifies that a rating country, when given, must be a two-letter code.</summary>
    /// <param name="ratingCountry">A malformed country code.</param>
    [Theory]
    [InlineData("")]
    [InlineData("DEU")]
    [InlineData("1A")]
    public void Create_InvalidRatingCountry_ReturnsRatingCountryInvalid(string ratingCountry)
    {
        // Act
        var result = Create(ratingCountry: ratingCountry);

        // Assert
        result.Error.Should().Be(AccountErrors.RatingCountryInvalid);
    }

    /// <summary>Verifies that an account always has a profile that can manage it.</summary>
    [Fact]
    public void Create_NoAdminProfile_ReturnsAdminProfileRequired()
    {
        // Act
        var noProfiles = Create(profiles: []);
        var missingProfiles = Account.Create(Samples.NewId(), "ana@example.com", "hash", false, 2, null, null, Samples.Now);
        var viewersOnly = Create(profiles: [Samples.Profile("Mia", isAccountAdmin: false)]);

        // Assert
        noProfiles.Error.Should().Be(AccountErrors.AdminProfileRequired);
        missingProfiles.Error.Should().Be(AccountErrors.AdminProfileRequired);
        viewersOnly.Error.Should().Be(AccountErrors.AdminProfileRequired);
    }

    /// <summary>Verifies that two profiles of one account cannot share a name, ignoring case.</summary>
    [Fact]
    public void Create_ProfileNameTwice_ReturnsProfileNameTaken()
    {
        // Act
        var result = Create(profiles: [Samples.Profile("Ana"), Samples.Profile("ANA", isAccountAdmin: false)]);

        // Assert
        result.Error.Should().Be(ProfileErrors.NameTaken);
        result.Error.Kind.Should().Be(ErrorKind.Conflict);
    }

    /// <summary>Verifies that two profiles cannot share an identifier or a household profile identifier.</summary>
    [Fact]
    public void Create_ProfileIdentifierTwice_Throws()
    {
        // Arrange
        var sharedId = Samples.NewId();
        var sameId = () => Create(profiles:
        [
            Profile.Create(sharedId, Samples.NewId(), "Ana", Samples.Now, isAccountAdmin: true).Value,
            Profile.Create(sharedId, Samples.NewId(), "Mia", Samples.Now).Value,
        ]);
        var sameHouseholdId = () => Create(profiles:
        [
            Profile.Create(Samples.NewId(), sharedId, "Ana", Samples.Now, isAccountAdmin: true).Value,
            Profile.Create(Samples.NewId(), sharedId, "Mia", Samples.Now).Value,
        ]);

        // Assert
        sameId.Should().Throw<ArgumentException>().WithParameterName("profiles");
        sameHouseholdId.Should().Throw<ArgumentException>().WithParameterName("profiles");
    }

    /// <summary>Verifies that the list of profiles cannot be changed through the array it was created from.</summary>
    [Fact]
    public void Create_ProfilesArrayChangedAfterwards_KeepsItsOwnCopy()
    {
        // Arrange
        var original = Samples.Profile("Ana");
        Profile[] profiles = [original];
        var account = Create(profiles: profiles).Value;

        // Act
        profiles[0] = Samples.Profile("Someone else");

        // Assert
        account.Profiles.Should().Equal(original);
    }

    /// <summary>Verifies that values only the server supplies are checked with exceptions.</summary>
    /// <param name="passwordHash">A missing or blank password hash.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Create_BlankPasswordHash_Throws(string? passwordHash)
    {
        // Act
        var act = () => Account.Create(Samples.NewId(), "ana@example.com", passwordHash!, false, 2, null, [Samples.Profile()], Samples.Now);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(nameof(passwordHash));
    }

    /// <summary>Verifies that the identifier is required and that an account cannot change before it was created.</summary>
    [Fact]
    public void Create_EmptyIdOrUpdatedBeforeCreated_Throws()
    {
        // Act
        var emptyId = () => Account.Create(Guid.Empty, "ana@example.com", "hash", false, 2, null, [Samples.Profile()], Samples.Now);
        var updatedBeforeCreated = () => Account.Create(
            Samples.NewId(), "ana@example.com", "hash", false, 2, null, [Samples.Profile()], Samples.Now, Samples.Now.AddSeconds(-1));

        // Assert
        emptyId.Should().Throw<ArgumentException>().WithParameterName("id");
        updatedBeforeCreated.Should().Throw<ArgumentException>().WithParameterName("updatedAt");
    }

    private static Result<Account> Create(
        string? email = "ana@example.com",
        int maxConcurrentStreams = Account.DefaultMaxConcurrentStreams,
        string? ratingCountry = "US",
        IEnumerable<Profile>? profiles = null,
        bool isHousehold = false) =>
        Account.Create(Samples.NewId(), email, "hash", false, maxConcurrentStreams, ratingCountry, profiles ?? [Samples.Profile()], Samples.Now, isHousehold: isHousehold);
}
