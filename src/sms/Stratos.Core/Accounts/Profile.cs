// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Accounts;

/// <summary>
/// One viewer inside an account, with their own PIN, history, and resume points. Part of the
/// <see cref="Account"/> aggregate: profiles are loaded and saved with their account.
/// </summary>
/// <remarks>
/// Immutable. <see cref="Create"/> is the only way to get an instance; a change creates a new
/// instance with the same <see cref="Entity.Id"/>. Rules that span profiles (unique names, one admin) are
/// the account's.
/// </remarks>
public sealed class Profile : Entity
{
    /// <summary>The largest number of characters in a profile name.</summary>
    public const int MaxNameLength = 50;

    private Profile(Guid id, Guid householdProfileId, string name, DateTimeOffset createdAt, DateTimeOffset updatedAt)
        : base(id)
    {
        HouseholdProfileId = householdProfileId;
        Name = name;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Gets the portable identifier that links the same person's profiles across servers
    /// (DECISIONS.md D-14). It stays the same when a household is copied to another server.
    /// </summary>
    public Guid HouseholdProfileId { get; }

    /// <summary>Gets the display name. Unique inside the account, ignoring case.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the hash of the PIN that switching to the profile asks for, or <c>null</c> when it has
    /// none. Never logged and never sent to clients.
    /// </summary>
    public string? PinHash { get; private init; }

    /// <summary>
    /// Gets the profile's own PIN key as this server stores it: wrapped with the server's data protection, opaque to
    /// everything but the PIN hasher, or <c>null</c> before the profile's first PIN (DECISIONS.md D-16). The key
    /// travels with the profile, so a profile moved to another account keeps its PIN (D-14). Never sent to clients.
    /// </summary>
    public string? PinKey { get; private init; }

    /// <summary>Gets a value indicating whether the profile may manage its account's profiles and rules.</summary>
    public bool IsAccountAdmin { get; private init; }

    /// <summary>Gets a value indicating whether this is a child's profile. A kids profile is never an account admin.</summary>
    public bool IsKid { get; private init; }

    /// <summary>
    /// Gets the identifier of the rating group that restricts the profile, or <c>null</c> for a
    /// profile without restrictions inside its account's library access (DECISIONS.md D-13).
    /// </summary>
    public Guid? RatingGroupId { get; private init; }

    /// <summary>
    /// Gets the language tag the profile uses for the interface and for subtitles (for example <c>hr</c> or
    /// <c>en-GB</c>), or <c>null</c> to follow the server's language (DECISIONS.md D-16).
    /// </summary>
    public string? Language { get; private init; }

    /// <summary>
    /// Gets the identifier of the profile's avatar in the <see cref="AvatarCatalog"/>, or <c>null</c> before one is
    /// stored (the storage picks a random one, PROF-09).
    /// </summary>
    public string? AvatarId { get; private init; }

    /// <summary>Gets when the profile was created, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>
    /// Gets when the profile last changed, in UTC. Clients that keep a household in step across
    /// servers let the latest change win (DECISIONS.md D-14).
    /// </summary>
    public DateTimeOffset UpdatedAt { get; }

    /// <summary>Creates a profile, new or from stored data.</summary>
    /// <param name="id">The identifier of the profile on this server.</param>
    /// <param name="householdProfileId">The portable identifier that links the profile across servers.</param>
    /// <param name="name">The display name. Surrounding white space is removed.</param>
    /// <param name="createdAt">When the profile was created.</param>
    /// <param name="pinHash">The hash of the profile's PIN, or <c>null</c> for no PIN.</param>
    /// <param name="isAccountAdmin">Whether the profile may manage its account.</param>
    /// <param name="isKid">Whether this is a child's profile.</param>
    /// <param name="ratingGroupId">The identifier of the rating group that restricts the profile.</param>
    /// <param name="updatedAt">When the profile last changed. Defaults to <paramref name="createdAt"/>.</param>
    /// <param name="language">The language tag, or <c>null</c> to follow the server's language.</param>
    /// <param name="pinKey">The profile's wrapped PIN key (see <see cref="PinKey"/>), or <c>null</c>.</param>
    /// <param name="avatarId">The avatar's identifier in the <see cref="AvatarCatalog"/>, or <c>null</c> for none yet.</param>
    /// <returns>
    /// The profile, or <see cref="ProfileErrors.NameInvalid"/>, <see cref="ProfileErrors.KidCannotBeAdmin"/>,
    /// <see cref="ProfileErrors.LanguageInvalid"/>, or <see cref="ProfileErrors.AvatarInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// Thrown for values only the server itself supplies: an empty identifier, a blank <paramref name="pinHash"/> or
    /// <paramref name="pinKey"/>, a PIN hash without a PIN key, or an <paramref name="updatedAt"/> earlier than
    /// <paramref name="createdAt"/>.
    /// </exception>
    public static Result<Profile> Create(
        Guid id,
        Guid householdProfileId,
        string? name,
        DateTimeOffset createdAt,
        string? pinHash = null,
        bool isAccountAdmin = false,
        bool isKid = false,
        Guid? ratingGroupId = null,
        DateTimeOffset? updatedAt = null,
        string? language = null,
        string? pinKey = null,
        string? avatarId = null)
    {
        DomainRules.RequireId(id, nameof(id));
        DomainRules.RequireId(householdProfileId, nameof(householdProfileId));
        if (ratingGroupId is { } group)
        {
            DomainRules.RequireId(group, nameof(ratingGroupId));
        }

        if (pinHash is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(pinHash);
            if (pinKey is null)
            {
                throw new ArgumentException("A PIN hash cannot be checked without the profile's PIN key.", nameof(pinKey));
            }
        }

        if (pinKey is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(pinKey);
        }

        var (created, updated) = DomainRules.NormalizeTimestamps(createdAt, updatedAt, nameof(updatedAt));

        var validName = DomainRules.NormalizeText(name, MaxNameLength);
        if (validName is null)
        {
            return ProfileErrors.NameInvalid;
        }

        if (language is not null && !DomainRules.IsLanguageTag(language))
        {
            return ProfileErrors.LanguageInvalid;
        }

        if (avatarId is not null && !AvatarCatalog.Contains(avatarId))
        {
            return ProfileErrors.AvatarInvalid;
        }

        return isKid && isAccountAdmin
            ? ProfileErrors.KidCannotBeAdmin
            : new Profile(id, householdProfileId, validName, created, updated)
            {
                PinHash = pinHash,
                PinKey = pinKey,
                IsAccountAdmin = isAccountAdmin,
                IsKid = isKid,
                RatingGroupId = ratingGroupId,
                Language = language,
                AvatarId = avatarId,
            };
    }

    /// <summary>Returns the profile with other details. Its identifiers, PIN, and rating group stay.</summary>
    /// <param name="name">The display name.</param>
    /// <param name="isAccountAdmin">Whether the profile may manage its account.</param>
    /// <param name="isKid">Whether this is a child's profile.</param>
    /// <param name="language">The language tag, or <c>null</c> to follow the server's language.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <returns>
    /// The changed profile, or <see cref="ProfileErrors.NameInvalid"/>, <see cref="ProfileErrors.KidCannotBeAdmin"/>, or
    /// <see cref="ProfileErrors.LanguageInvalid"/>.
    /// </returns>
    public Result<Profile> With(string? name, bool isAccountAdmin, bool isKid, string? language, DateTimeOffset changedAt) =>
        Create(Id, HouseholdProfileId, name, CreatedAt, PinHash, isAccountAdmin, isKid, RatingGroupId, changedAt, language, PinKey, AvatarId);

    /// <summary>Returns the profile with another PIN, or without a PIN. The PIN key stays when the PIN is removed.</summary>
    /// <param name="pinHash">The hash of the new PIN, or <c>null</c> for no PIN.</param>
    /// <param name="pinKey">The wrapped PIN key the hash was made with; ignored when <paramref name="pinHash"/> is <c>null</c>.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <returns>The changed profile.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="pinHash"/> or <paramref name="pinKey"/> is blank.</exception>
    public Profile WithPin(string? pinHash, string? pinKey, DateTimeOffset changedAt) =>
        Create(Id, HouseholdProfileId, Name, CreatedAt, pinHash, IsAccountAdmin, IsKid, RatingGroupId, changedAt, Language, pinHash is null ? PinKey : pinKey, AvatarId).Value;

    /// <summary>Returns the profile with another avatar.</summary>
    /// <param name="avatarId">The avatar's identifier in the <see cref="AvatarCatalog"/>.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <returns>The changed profile, or <see cref="ProfileErrors.AvatarInvalid"/>.</returns>
    public Result<Profile> WithAvatar(string? avatarId, DateTimeOffset changedAt) =>
        AvatarCatalog.Contains(avatarId)
            ? Create(Id, HouseholdProfileId, Name, CreatedAt, PinHash, IsAccountAdmin, IsKid, RatingGroupId, changedAt, Language, PinKey, avatarId)
            : ProfileErrors.AvatarInvalid;
}
