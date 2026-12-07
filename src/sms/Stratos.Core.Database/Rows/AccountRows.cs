// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>accounts</c>. See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class AccountRow
{
    /// <summary>Gets or sets the account identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the e-mail address.</summary>
    public required string Email { get; set; }

    /// <summary>Gets or sets the password hash.</summary>
    public required string PasswordHash { get; set; }

    /// <summary>Gets or sets a value indicating whether the account administers the server.</summary>
    public bool IsServerAdmin { get; set; }

    /// <summary>Gets or sets a value indicating whether the account is the server's owner.</summary>
    public bool IsOwner { get; set; }

    /// <summary>Gets or sets the number of streams the account may play at once.</summary>
    public int MaxConcurrentStreams { get; set; }

    /// <summary>Gets or sets a value indicating whether this is a household account.</summary>
    public bool IsHousehold { get; set; }

    /// <summary>Gets or sets a value indicating whether the account sees every library.</summary>
    public bool AllLibraries { get; set; }

    /// <summary>Gets or sets a value indicating whether the account may sign in from outside the home network when remote sign-in is limited.</summary>
    public bool AllowsRemoteSignIn { get; set; }

    /// <summary>Gets or sets the account's rating country.</summary>
    public string? RatingCountry { get; set; }

    /// <summary>Gets or sets when the account was created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets when the account was last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Describes an account for a write statement.</summary>
    /// <param name="account">The account.</param>
    /// <returns>The row.</returns>
    public static AccountRow From(Account account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return new()
        {
            Id = account.Id,
            Email = account.Email,
            PasswordHash = account.PasswordHash,
            IsServerAdmin = account.IsServerAdmin,
            IsOwner = account.IsOwner,
            MaxConcurrentStreams = account.MaxConcurrentStreams,
            IsHousehold = account.IsHousehold,
            AllLibraries = account.HasAllLibraries,
            AllowsRemoteSignIn = account.AllowsRemoteSignIn,
            RatingCountry = account.RatingCountry,
            CreatedAt = account.CreatedAt,
            UpdatedAt = account.UpdatedAt,
        };
    }

    /// <summary>Rebuilds the account. A row that breaks a rule is corrupt data, so this throws.</summary>
    /// <param name="profiles">The rows of the account's profiles.</param>
    /// <returns>The account.</returns>
    public Account ToEntity(IEnumerable<ProfileRow> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        return Account.Create(
            Id,
            Email,
            PasswordHash,
            IsServerAdmin,
            MaxConcurrentStreams,
            RatingCountry,
            profiles.Select(profile => profile.ToEntity()),
            CreatedAt,
            UpdatedAt,
            IsHousehold,
            AllLibraries,
            AllowsRemoteSignIn,
            IsOwner).Value;
    }

    /// <summary>Converts the row to the API contract. The password hash is left out.</summary>
    /// <param name="profiles">The profile rows of this account.</param>
    /// <param name="libraryIds">The libraries chosen for the account; ignored when it sees all of them.</param>
    /// <returns>The account as clients see it.</returns>
    public AccountDto ToDto(IEnumerable<ProfileRow> profiles, IEnumerable<Guid> libraryIds)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(libraryIds);
        return new(
            Id,
            Email,
            IsServerAdmin,
            IsHousehold,
            MaxConcurrentStreams,
            AllLibraries,
            [.. profiles.Select(profile => profile.ToDto(IsServerAdmin))],
            CreatedAt,
            RatingCountry,
            AllLibraries ? null : [.. libraryIds.Order()],
            AllowsRemoteSignIn,
            IsOwner);
    }
}

/// <summary>A row of <c>profiles</c>.</summary>
public sealed class ProfileRow
{
    /// <summary>Gets or sets the profile identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the identifier of the account the profile belongs to.</summary>
    public Guid AccountId { get; set; }

    /// <summary>Gets or sets the identifier that stays the same on every server of the household.</summary>
    public Guid HouseholdProfileId { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the PIN hash.</summary>
    public string? PinHash { get; set; }

    /// <summary>Gets or sets a value indicating whether the profile administers the account.</summary>
    public bool IsAccountAdmin { get; set; }

    /// <summary>Gets or sets a value indicating whether the profile is a kids profile.</summary>
    public bool IsKid { get; set; }

    /// <summary>Gets or sets the rating group of the profile.</summary>
    public Guid? RatingGroupId { get; set; }

    /// <summary>Gets or sets the language tag of the profile, or <c>null</c> to follow the server.</summary>
    public string? Language { get; set; }

    /// <summary>Gets or sets the identifier of the profile's built-in avatar.</summary>
    public string? AvatarId { get; set; }

    /// <summary>Gets or sets the wrapped PIN key.</summary>
    public string? PinKey { get; set; }

    /// <summary>Gets or sets when the profile was created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets when the profile was last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Describes a profile for a write statement.</summary>
    /// <param name="accountId">The identifier of the account the profile belongs to.</param>
    /// <param name="profile">The profile.</param>
    /// <returns>The row.</returns>
    public static ProfileRow From(Guid accountId, Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new()
        {
            Id = profile.Id,
            AccountId = accountId,
            HouseholdProfileId = profile.HouseholdProfileId,
            Name = profile.Name,
            PinHash = profile.PinHash,
            IsAccountAdmin = profile.IsAccountAdmin,
            IsKid = profile.IsKid,
            RatingGroupId = profile.RatingGroupId,
            Language = profile.Language,
            AvatarId = profile.AvatarId ?? AvatarCatalog.DefaultFor(profile.Id),
            PinKey = profile.PinKey,
            CreatedAt = profile.CreatedAt,
            UpdatedAt = profile.UpdatedAt,
        };
    }

    /// <summary>Rebuilds the profile. A row that breaks a rule is corrupt data, so this throws.</summary>
    /// <returns>The profile.</returns>
    public Profile ToEntity() => Profile.Create(
        Id,
        HouseholdProfileId,
        Name,
        CreatedAt,
        PinHash,
        IsAccountAdmin,
        IsKid,
        RatingGroupId,
        UpdatedAt,
        Language,
        PinKey,
        AvatarId).Value;

    /// <summary>Converts the row to the API contract. The PIN hash becomes a flag.</summary>
    /// <param name="accountIsServerAdmin">Whether the profile's account manages the server.</param>
    /// <returns>The profile as clients see it.</returns>
    public ProfileDto ToDto(bool accountIsServerAdmin) => new(
        Id,
        AccountId,
        HouseholdProfileId,
        Name,
        ProfileRoles.For(accountIsServerAdmin, IsAccountAdmin),
        HasPin: PinHash is not null,
        IsKid,
        AvatarUrl: $"/api/v1/avatars/256/{AvatarId ?? AvatarCatalog.DefaultFor(Id)}.webp",
        Language: Language);
}
