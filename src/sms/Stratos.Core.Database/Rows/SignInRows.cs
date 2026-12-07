// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.SignIns;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>devices</c>.</summary>
public sealed class DeviceRow
{
    /// <summary>Gets or sets the account.</summary>
    public Guid AccountId { get; set; }

    /// <summary>Gets or sets the install's Device ID.</summary>
    public Guid DeviceId { get; set; }

    /// <summary>Gets or sets the device's name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the app.</summary>
    public required string Client { get; set; }

    /// <summary>Gets or sets the app's version.</summary>
    public required string ClientVersion { get; set; }

    /// <summary>Gets or sets when the device first signed in.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets when the device was last seen.</summary>
    public DateTimeOffset LastSeenAt { get; set; }

    /// <summary>Creates the row of a device.</summary>
    /// <param name="device">The device.</param>
    /// <returns>The row.</returns>
    public static DeviceRow From(Device device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return new()
        {
            AccountId = device.AccountId,
            DeviceId = device.DeviceId,
            Name = device.Name,
            Client = device.Client,
            ClientVersion = device.ClientVersion,
            CreatedAt = device.CreatedAt,
            LastSeenAt = device.LastSeenAt,
        };
    }
}

/// <summary>A row of <c>sign_ins</c>.</summary>
public sealed class SignInRow
{
    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public Guid AccountId { get; set; }

    /// <summary>Gets or sets the install's Device ID.</summary>
    public Guid DeviceId { get; set; }

    /// <summary>Gets or sets the chosen profile.</summary>
    public Guid? ProfileId { get; set; }

    /// <summary>Gets or sets the kind as stored (<c>native</c>, <c>compat</c>).</summary>
    public required string Kind { get; set; }

    /// <summary>Gets or sets when the sign-in began.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets its absolute end.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Gets or sets when it was last used.</summary>
    public DateTimeOffset LastUsedAt { get; set; }

    /// <summary>Gets or sets when it was ended early.</summary>
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Creates the row of a sign-in.</summary>
    /// <param name="signIn">The sign-in.</param>
    /// <returns>The row.</returns>
    public static SignInRow From(SignIn signIn)
    {
        ArgumentNullException.ThrowIfNull(signIn);
        return new()
        {
            Id = signIn.Id,
            AccountId = signIn.AccountId,
            DeviceId = signIn.DeviceId,
            ProfileId = signIn.ProfileId,
            Kind = EnumText.ToText(signIn.Kind),
            CreatedAt = signIn.CreatedAt,
            ExpiresAt = signIn.ExpiresAt,
            LastUsedAt = signIn.LastUsedAt,
            RevokedAt = signIn.RevokedAt,
        };
    }

    /// <summary>Converts the row to the sign-in.</summary>
    /// <returns>The sign-in.</returns>
    public SignIn ToEntity() =>
        new(Id, AccountId, DeviceId, ProfileId, EnumText.Parse<SignInKind>(Kind), CreatedAt, ExpiresAt, LastUsedAt, RevokedAt);
}

/// <summary>A row of <c>refresh_tokens</c>.</summary>
public sealed class RefreshTokenRow
{
    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the sign-in (the token family).</summary>
    public Guid FamilyId { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public Guid AccountId { get; set; }

    /// <summary>Gets or sets the hash of the token.</summary>
    public required byte[] TokenHash { get; set; }

    /// <summary>Gets or sets when it was issued.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets when it stops working.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Gets or sets when it was exchanged.</summary>
    public DateTimeOffset? RotatedAt { get; set; }

    /// <summary>Gets or sets when it was ended.</summary>
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Gets or sets its successor.</summary>
    public Guid? ReplacedById { get; set; }

    /// <summary>Creates the row of a refresh token.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The row.</returns>
    public static RefreshTokenRow From(RefreshToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return new()
        {
            Id = token.Id,
            FamilyId = token.SignInId,
            AccountId = token.AccountId,
            TokenHash = token.TokenHash,
            CreatedAt = token.CreatedAt,
            ExpiresAt = token.ExpiresAt,
            RotatedAt = token.RotatedAt,
            RevokedAt = token.RevokedAt,
            ReplacedById = token.ReplacedById,
        };
    }

    /// <summary>Converts the row to the token.</summary>
    /// <returns>The token.</returns>
    public RefreshToken ToEntity() => new(Id, FamilyId, AccountId, TokenHash, CreatedAt, ExpiresAt, RotatedAt, RevokedAt, ReplacedById);
}

/// <summary>A row of <c>profile_start_tokens</c> (GAPS #126).</summary>
public sealed class StartProfileTokenRow
{
    /// <summary>Gets or sets the sign-in.</summary>
    public Guid SignInId { get; set; }

    /// <summary>Gets or sets the profile.</summary>
    public Guid ProfileId { get; set; }

    /// <summary>Gets or sets the SHA-256 hash of the token.</summary>
    public required byte[] TokenHash { get; set; }

    /// <summary>Gets or sets the stamp of the profile's state it was issued under.</summary>
    public required byte[] ProfileStamp { get; set; }

    /// <summary>Gets or sets when it was issued.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Creates the row of a start token.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The row.</returns>
    public static StartProfileTokenRow From(StartProfileToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return new() { SignInId = token.SignInId, ProfileId = token.ProfileId, TokenHash = token.TokenHash, ProfileStamp = token.ProfileStamp, CreatedAt = token.CreatedAt };
    }

    /// <summary>Creates the start token of this row.</summary>
    /// <returns>The token.</returns>
    public StartProfileToken ToEntity() => new(SignInId, ProfileId, TokenHash, ProfileStamp, CreatedAt);
}
