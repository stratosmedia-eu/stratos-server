// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Ids;

namespace Stratos.Core.Tests.Accounts.Commands;

/// <summary>Tests the built-in avatars and who may change a profile's avatar (PROF-09).</summary>
public sealed class ProfileAvatarTests
{
    private static readonly DateTimeOffset _start = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryAccountRepository _accounts = new();
    private readonly FixedTimeProvider _time = new(_start);
    private readonly UuidV7Generator _ids;

    /// <summary>Creates the identifier generator on the test clock.</summary>
    public ProfileAvatarTests() => _ids = new(_time);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that every identifier is unique, lower-case words, and has a readable name.</summary>
    [Fact]
    public void Catalog_Ids_AreUniqueSlugsWithNames()
    {
        // Arrange / Act
        var ids = AvatarCatalog.Ids;

        // Assert
        ids.Should().OnlyHaveUniqueItems().And.OnlyContain(id => System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z]+(-[a-z]+)*$"));
        AvatarCatalog.NameOf("ringed-ocean").Should().Be("Ringed ocean");
        AvatarCatalog.Contains(AvatarCatalog.DefaultFor(Guid.CreateVersion7())).Should().BeTrue();
        var id = Guid.CreateVersion7();
        AvatarCatalog.DefaultFor(id).Should().Be(AvatarCatalog.DefaultFor(id));
        AvatarCatalog.Contains("nope").Should().BeFalse();
    }

    /// <summary>Verifies that a profile changes its own avatar, and an account admin changes another profile's.</summary>
    [Fact]
    public async Task SetAvatar_OwnProfileOrAdmin_Stores()
    {
        // Arrange
        var (account, admin, kid) = await SeedAsync();
        var handler = new SetProfileAvatarHandler(_accounts, _time);

        // Act
        var own = await handler.HandleAsync(account.Id, kid.Id, kid.Id, "lunar-arch", Cancel);
        var byAdmin = await handler.HandleAsync(account.Id, admin.Id, kid.Id, "amber-comet", Cancel);

        // Assert
        own.IsSuccess.Should().BeTrue();
        byAdmin.IsSuccess.Should().BeTrue();
        (await _accounts.GetByIdAsync(account.Id, Cancel))!.Profiles.Single(each => each.Id == kid.Id).AvatarId.Should().Be("amber-comet");
    }

    /// <summary>Verifies that another non-admin profile is refused, an unknown avatar is invalid, and another account's profile is not found.</summary>
    [Fact]
    public async Task SetAvatar_NotAllowedOrInvalid_ReturnsTheErrorAndKeepsTheAvatar()
    {
        // Arrange
        var (account, admin, kid) = await SeedAsync();
        var handler = new SetProfileAvatarHandler(_accounts, _time);

        // Act
        var kidOnAdmin = await handler.HandleAsync(account.Id, kid.Id, admin.Id, "lunar-arch", Cancel);
        var unknown = await handler.HandleAsync(account.Id, admin.Id, kid.Id, "not-an-avatar", Cancel);
        var foreign = await handler.HandleAsync(Guid.CreateVersion7(), admin.Id, kid.Id, "lunar-arch", Cancel);

        // Assert
        kidOnAdmin.Error.Should().Be(ProfileErrors.AvatarNotAllowed);
        unknown.Error.Should().Be(ProfileErrors.AvatarInvalid);
        foreign.Error.Should().Be(ProfileErrors.NotFound(kid.Id));
        (await _accounts.GetByIdAsync(account.Id, Cancel))!.Profiles.Should().OnlyContain(each => each.AvatarId == null);
    }

    private async Task<(Account Account, Profile Admin, Profile Kid)> SeedAsync()
    {
        var admin = Profile.Create(_ids.NewId(), _ids.NewId(), "Ana", _start, isAccountAdmin: true).Value;
        var kid = Profile.Create(_ids.NewId(), _ids.NewId(), "Mia", _start, isKid: true).Value;
        var account = Account.Create(_ids.NewId(), "ana@example.test", "hash", false, 2, null, [admin, kid], _start).Value;
        (await _accounts.AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();
        return (account, admin, kid);
    }
}
