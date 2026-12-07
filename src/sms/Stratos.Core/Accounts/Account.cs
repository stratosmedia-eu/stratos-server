// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Accounts;

/// <summary>
/// A household: the server owner's family, or an invited friend's family (DECISIONS.md D-14). The
/// aggregate root for its <see cref="Profile"/> list.
/// </summary>
/// <remarks>
/// <para>
/// One sign-in (e-mail and password) per account; the people in it are its profiles.
/// </para>
/// <para>
/// Immutable. <see cref="Create"/> is the only way to get an instance, so an account always satisfies
/// its rules; a change creates a new instance with the same <see cref="Entity.Id"/>.
/// </para>
/// </remarks>
public sealed class Account : Entity
{
    /// <summary>The largest number of characters in an e-mail address.</summary>
    public const int MaxEmailLength = 254;

    /// <summary>The stream limit of an account when the server admin sets none (DECISIONS.md D-16).</summary>
    public const int DefaultMaxConcurrentStreams = 5;

    /// <summary>The stream limit that means "no limit" (DECISIONS.md D-16).</summary>
    public const int UnlimitedStreams = 0;

    /// <summary>The most profiles an account can have when the server admin sets no limit (GAPS #44; owner, 2026-10-12).</summary>
    public const int DefaultMaxProfiles = 20;

    /// <summary>The highest profile limit a server admin can set: a bound on what one request can make the server store.</summary>
    public const int MaxProfilesCeiling = 100;

    /// <summary>The highest stream limit an account can have.</summary>
    public const int MaxConcurrentStreamsLimit = 100;

    private Account(
        Guid id,
        string email,
        string passwordHash,
        bool isServerAdmin,
        int maxConcurrentStreams,
        string? ratingCountry,
        IReadOnlyList<Profile> profiles,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        bool isHousehold,
        bool hasAllLibraries,
        bool allowsRemoteSignIn,
        bool isOwner)
        : base(id)
    {
        Email = email;
        PasswordHash = passwordHash;
        IsServerAdmin = isServerAdmin;
        MaxConcurrentStreams = maxConcurrentStreams;
        IsHousehold = isHousehold;
        HasAllLibraries = hasAllLibraries;
        AllowsRemoteSignIn = allowsRemoteSignIn;
        IsOwner = isOwner;
        RatingCountry = ratingCountry;
        Profiles = profiles;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    /// <summary>Gets the e-mail address the account signs in with, in lower case. Unique on the server (the repository reports a clash).</summary>
    public string Email { get; }

    /// <summary>Gets the Argon2id hash of the account's password. Never logged and never sent to clients.</summary>
    public string PasswordHash { get; }

    /// <summary>Gets a value indicating whether the account's admins also manage the server itself.</summary>
    public bool IsServerAdmin { get; }

    /// <summary>
    /// Gets how many streams the account's profiles may play at the same time; <see cref="UnlimitedStreams"/> (0)
    /// means no limit. The limit belongs to the account, never to a profile (DECISIONS.md D-16).
    /// </summary>
    public int MaxConcurrentStreams { get; }

    /// <summary>
    /// Gets a value indicating whether this is a household account: one invited with the "household" box ticked,
    /// which starts from the server owner's own household defaults instead of the access wizard (DECISIONS.md D-16).
    /// The server owner's own account is a household account.
    /// </summary>
    public bool IsHousehold { get; }

    /// <summary>
    /// Gets a value indicating whether the account sees every library, also those added later (the server owner's account
    /// and household accounts, DECISIONS.md D-16). Otherwise it sees the libraries the server admin chose for it
    /// (<see cref="ILibraryAccessStore"/>). The hard boundary of the visibility filter (D-13).
    /// </summary>
    public bool HasAllLibraries { get; }

    /// <summary>
    /// Gets a value indicating whether the account may sign in from outside the home network when the server admin has
    /// limited remote sign-in to selected accounts (NET1-04). While that setting is off, every account may.
    /// </summary>
    public bool AllowsRemoteSignIn { get; }

    /// <summary>
    /// Gets a value indicating whether this is the server's owner (SSM-08.3). The server has exactly one owner, always a
    /// server admin; the owner's account cannot be deleted, and the role moves only by an ownership transfer.
    /// </summary>
    public bool IsOwner { get; }

    /// <summary>
    /// Gets the country whose rating system the account sees and configures (an upper-case ISO 3166-1
    /// alpha-2 code), or <c>null</c> to follow the server's default (DECISIONS.md D-13).
    /// </summary>
    public string? RatingCountry { get; }

    /// <summary>
    /// Gets the profiles of the account. At least one of them is an account admin, and no two share a
    /// name (ignoring case).
    /// </summary>
    public IReadOnlyList<Profile> Profiles { get; }

    /// <summary>Gets when the account was created, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>Gets when the account or its list of profiles last changed, in UTC.</summary>
    public DateTimeOffset UpdatedAt { get; }

    /// <summary>Creates an account, new or from stored data.</summary>
    /// <param name="id">The identifier of the account.</param>
    /// <param name="email">The e-mail address. It is trimmed and converted to lower case.</param>
    /// <param name="passwordHash">The Argon2id hash of the password.</param>
    /// <param name="isServerAdmin">Whether the account's admins also manage the server.</param>
    /// <param name="maxConcurrentStreams">How many streams the account may play at the same time.</param>
    /// <param name="ratingCountry">The two-letter country code of the account's rating system, or <c>null</c> for the server default.</param>
    /// <param name="profiles">The profiles of the account.</param>
    /// <param name="createdAt">When the account was created.</param>
    /// <param name="updatedAt">When the account last changed. Defaults to <paramref name="createdAt"/>.</param>
    /// <param name="isHousehold">Whether this is a household account (see <see cref="IsHousehold"/>).</param>
    /// <param name="hasAllLibraries">Whether the account sees every library (see <see cref="HasAllLibraries"/>).</param>
    /// <param name="allowsRemoteSignIn">Whether the account may sign in from outside when remote sign-in is limited (see <see cref="AllowsRemoteSignIn"/>).</param>
    /// <param name="isOwner">Whether this is the server's owner (see <see cref="IsOwner"/>); only a server admin can be.</param>
    /// <returns>
    /// The account, or <see cref="AccountErrors.EmailInvalid"/>, <see cref="AccountErrors.MaxConcurrentStreamsInvalid"/>,
    /// <see cref="AccountErrors.RatingCountryInvalid"/>, <see cref="AccountErrors.AdminProfileRequired"/>,
    /// or <see cref="ProfileErrors.NameTaken"/>.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// Thrown for values only the server itself supplies: an empty identifier, a blank
    /// <paramref name="passwordHash"/>, two profiles with the same identifier or the same household
    /// profile identifier, or an <paramref name="updatedAt"/> earlier than <paramref name="createdAt"/>.
    /// </exception>
    public static Result<Account> Create(
        Guid id,
        string? email,
        string passwordHash,
        bool isServerAdmin,
        int maxConcurrentStreams,
        string? ratingCountry,
        IEnumerable<Profile>? profiles,
        DateTimeOffset createdAt,
        DateTimeOffset? updatedAt = null,
        bool isHousehold = false,
        bool hasAllLibraries = false,
        bool allowsRemoteSignIn = false,
        bool isOwner = false)
    {
        DomainRules.RequireId(id, nameof(id));
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        var (created, updated) = DomainRules.NormalizeTimestamps(createdAt, updatedAt, nameof(updatedAt));

        Profile[] profileList = [.. profiles ?? []];
        if (profileList.Select(profile => profile.Id).Distinct().Count() != profileList.Length
            || profileList.Select(profile => profile.HouseholdProfileId).Distinct().Count() != profileList.Length)
        {
            throw new ArgumentException("Two profiles of an account cannot share an identifier.", nameof(profiles));
        }

        var validEmail = NormalizeEmail(email);
        if (validEmail is null)
        {
            return AccountErrors.EmailInvalid;
        }

        if (maxConcurrentStreams is < UnlimitedStreams or > MaxConcurrentStreamsLimit)
        {
            return AccountErrors.MaxConcurrentStreamsInvalid;
        }

        var validCountry = ratingCountry is null ? null : DomainRules.NormalizeCountry(ratingCountry);
        if (ratingCountry is not null && validCountry is null)
        {
            return AccountErrors.RatingCountryInvalid;
        }

        if (isOwner && !isServerAdmin)
        {
            throw new ArgumentException("The owner of the server manages the server.", nameof(isOwner));
        }

        if (!profileList.Any(profile => profile.IsAccountAdmin))
        {
            return AccountErrors.AdminProfileRequired;
        }

        return profileList.Select(profile => profile.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != profileList.Length
            ? ProfileErrors.NameTaken
            : new Account(id, validEmail, passwordHash, isServerAdmin, maxConcurrentStreams, validCountry, profileList, created, updated, isHousehold, hasAllLibraries, allowsRemoteSignIn, isOwner);
    }

    /// <summary>Gets a value indicating whether every profile needs a PIN (PROF-12): true as soon as the account has a kids profile.</summary>
    public bool RequiresPins => Profiles.Any(profile => profile.IsKid);

    /// <summary>Returns the account with another list of profiles. Every rule of <see cref="Create"/> is checked again.</summary>
    /// <param name="profiles">The new list of profiles.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <returns>The changed account, or <see cref="AccountErrors.AdminProfileRequired"/> or <see cref="ProfileErrors.NameTaken"/>.</returns>
    public Result<Account> WithProfiles(IEnumerable<Profile> profiles, DateTimeOffset changedAt) =>
        Create(Id, Email, PasswordHash, IsServerAdmin, MaxConcurrentStreams, RatingCountry, profiles, CreatedAt, changedAt, IsHousehold, HasAllLibraries, AllowsRemoteSignIn, IsOwner);

    /// <summary>Returns the account with another password hash.</summary>
    /// <param name="passwordHash">The Argon2id hash of the new password.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <returns>The changed account.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="passwordHash"/> is blank.</exception>
    public Account WithPasswordHash(string passwordHash, DateTimeOffset changedAt) =>
        Create(Id, Email, passwordHash, IsServerAdmin, MaxConcurrentStreams, RatingCountry, Profiles, CreatedAt, changedAt, IsHousehold, HasAllLibraries, AllowsRemoteSignIn, IsOwner).Value;

    /// <summary>Returns the account with other limits: what the server admin sets for a household (DECISIONS.md D-16).</summary>
    /// <param name="maxConcurrentStreams">How many streams the account may play at the same time; 0 means no limit.</param>
    /// <param name="isHousehold">Whether this is a household account.</param>
    /// <param name="ratingCountry">The two-letter country code of the account's rating system, or <c>null</c> for the server default.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <returns>
    /// The changed account, or <see cref="AccountErrors.MaxConcurrentStreamsInvalid"/> or <see cref="AccountErrors.RatingCountryInvalid"/>.
    /// </returns>
    public Result<Account> WithLimits(int maxConcurrentStreams, bool isHousehold, string? ratingCountry, DateTimeOffset changedAt) =>
        Create(Id, Email, PasswordHash, IsServerAdmin, maxConcurrentStreams, ratingCountry, Profiles, CreatedAt, changedAt, isHousehold, HasAllLibraries, AllowsRemoteSignIn, IsOwner);

    /// <summary>Returns the account with every library or with only the chosen ones (the list itself is kept by <see cref="ILibraryAccessStore"/>).</summary>
    /// <param name="hasAllLibraries">Whether the account sees every library.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <returns>The changed account.</returns>
    public Account WithAllLibraries(bool hasAllLibraries, DateTimeOffset changedAt) =>
        Create(Id, Email, PasswordHash, IsServerAdmin, MaxConcurrentStreams, RatingCountry, Profiles, CreatedAt, changedAt, IsHousehold, hasAllLibraries, AllowsRemoteSignIn, IsOwner).Value;

    /// <summary>Returns the account with remote sign-in allowed or not (see <see cref="AllowsRemoteSignIn"/>).</summary>
    /// <param name="allowsRemoteSignIn">Whether the account may sign in from outside when remote sign-in is limited.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <returns>The changed account.</returns>
    public Account WithRemoteSignIn(bool allowsRemoteSignIn, DateTimeOffset changedAt) =>
        Create(Id, Email, PasswordHash, IsServerAdmin, MaxConcurrentStreams, RatingCountry, Profiles, CreatedAt, changedAt, IsHousehold, HasAllLibraries, allowsRemoteSignIn, IsOwner).Value;

    /// <summary>Returns the account with the owner role set or taken away (used by the ownership transfer only).</summary>
    /// <param name="isOwner">Whether the account is the owner.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <returns>The changed account.</returns>
    public Account WithOwner(bool isOwner, DateTimeOffset changedAt) =>
        Create(Id, Email, PasswordHash, IsServerAdmin, MaxConcurrentStreams, RatingCountry, Profiles, CreatedAt, changedAt, IsHousehold, HasAllLibraries, AllowsRemoteSignIn, isOwner).Value;

    private static string? NormalizeEmail(string? email)
    {
        var text = DomainRules.NormalizeText(email, MaxEmailLength);
        if (text is null || text.Any(char.IsWhiteSpace))
        {
            return null;
        }

        var at = text.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == text.LastIndexOf('@') && at < text.Length - 1 ? text.ToLowerInvariant() : null;
    }
}
