// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Streaming;
using Stratos.MediaServer.Streaming;
using Stratos.MediaServer.Tests.Identity;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>
/// Issuing and checking stream tokens (STR-01.2): lifetime from the duration, scope to item and device, expiry, and
/// revocation through the sign-in.
/// </summary>
public sealed class StreamTokenServiceTests : IDisposable
{
    private static readonly DateTimeOffset _start = new(2026, 10, 16, 20, 0, 0, TimeSpan.Zero);

    private readonly TestServerIdentity _identity = new();
    private readonly ManualTimeProvider _time = new(_start);
    private readonly ISignInStore _store = Substitute.For<ISignInStore>();
    private readonly RevokedSignIns _revoked;
    private readonly SignIn _signIn = new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), SignInKind.Native, _start, _start.AddDays(30), _start);
    private readonly Guid _itemId = Guid.CreateVersion7();
    private readonly StreamTokenService _service;

    /// <summary>Initializes a new instance of the <see cref="StreamTokenServiceTests"/> class.</summary>
    public StreamTokenServiceTests()
    {
        _revoked = new RevokedSignIns(_time);
        _store.GetAsync(_signIn.Id, Arg.Any<CancellationToken>()).Returns(_ => _signIn);
        _service = new StreamTokenService(_identity, _store, _revoked, _time);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose() => _identity.Dispose();

    /// <summary>Verifies that an issued token is valid for its item, names the sign-in's device, and lives duration + 30 minutes.</summary>
    [Fact]
    public async Task Validate_IssuedToken_ReturnsTheGrant()
    {
        // Arrange
        var issued = (await _service.IssueAsync(_itemId, _signIn.ProfileId!.Value, _signIn.Id, 2 * 3_600_000, Cancel)).Value;

        // Act
        var grant = await _service.ValidateAsync(issued.Token, _itemId, Cancel);

        // Assert
        issued.ExpiresAt.Should().Be(_start.AddHours(2.5));
        grant.IsSuccess.Should().BeTrue();
        grant.Value.Should().Be(new StreamGrant(_itemId, _signIn.ProfileId!.Value, _signIn.DeviceId, _signIn.Id, issued.ExpiresAt));
        issued.ToString().Should().NotContain(issued.Token);
    }

    /// <summary>Verifies that a token is refused for another item, and once expired with the expired error.</summary>
    [Fact]
    public async Task Validate_OtherItemOrExpired_IsRefused()
    {
        // Arrange
        var issued = (await _service.IssueAsync(_itemId, _signIn.ProfileId!.Value, _signIn.Id, null, Cancel)).Value;

        // Act
        var otherItem = await _service.ValidateAsync(issued.Token, Guid.CreateVersion7(), Cancel);
        _time.Advance(TimeSpan.FromHours(12) - TimeSpan.FromSeconds(1));
        var lastSecond = await _service.ValidateAsync(issued.Token, _itemId, Cancel);
        _time.Advance(TimeSpan.FromSeconds(1));
        var expired = await _service.ValidateAsync(issued.Token, _itemId, Cancel);

        // Assert
        otherItem.Error.Should().Be(AuthErrors.InvalidToken);
        lastSecond.IsSuccess.Should().BeTrue();
        expired.Error.Should().Be(AuthErrors.TokenExpired);
    }

    /// <summary>Verifies that a token stops working when its sign-in ends: in memory at once, in the store after a restart.</summary>
    [Fact]
    public async Task Validate_SignInEnded_IsRefused()
    {
        // Arrange
        var issued = (await _service.IssueAsync(_itemId, _signIn.ProfileId!.Value, _signIn.Id, null, Cancel)).Value;

        // Act
        _revoked.Add(_signIn.Id);
        var revokedInMemory = await _service.ValidateAsync(issued.Token, _itemId, Cancel);
        var restarted = new StreamTokenService(_identity, _store, new RevokedSignIns(_time), _time);
        _store.GetAsync(_signIn.Id, Arg.Any<CancellationToken>()).Returns(_signIn with { RevokedAt = _start });
        var revokedInStore = await restarted.ValidateAsync(issued.Token, _itemId, Cancel);
        _store.GetAsync(_signIn.Id, Arg.Any<CancellationToken>()).Returns((SignIn?)null);
        var deleted = await restarted.ValidateAsync(issued.Token, _itemId, Cancel);

        // Assert
        revokedInMemory.Error.Should().Be(AuthErrors.InvalidToken);
        revokedInStore.Error.Should().Be(AuthErrors.InvalidToken);
        deleted.Error.Should().Be(AuthErrors.InvalidToken);
    }

    /// <summary>Verifies that a token whose device no longer matches its sign-in is refused.</summary>
    [Fact]
    public async Task Validate_DeviceChanged_IsRefused()
    {
        // Arrange
        var issued = (await _service.IssueAsync(_itemId, _signIn.ProfileId!.Value, _signIn.Id, null, Cancel)).Value;
        _store.GetAsync(_signIn.Id, Arg.Any<CancellationToken>()).Returns(_signIn with { DeviceId = Guid.CreateVersion7() });

        // Act
        var result = await _service.ValidateAsync(issued.Token, _itemId, Cancel);

        // Assert
        result.Error.Should().Be(AuthErrors.InvalidToken);
    }

    /// <summary>
    /// Verifies that a token stops working once its sign-in left the token's profile (a new PIN, a deleted or demoted
    /// profile: SEC-R4, M1), and that no token is issued for a profile the sign-in is not on.
    /// </summary>
    [Fact]
    public async Task Validate_SignInLeftTheProfile_IsRefused()
    {
        // Arrange
        var issued = (await _service.IssueAsync(_itemId, _signIn.ProfileId!.Value, _signIn.Id, null, Cancel)).Value;
        _store.GetAsync(_signIn.Id, Arg.Any<CancellationToken>()).Returns(_signIn with { ProfileId = null });

        // Act
        var result = await _service.ValidateAsync(issued.Token, _itemId, Cancel);
        var forOtherProfile = await _service.IssueAsync(_itemId, Guid.CreateVersion7(), _signIn.Id, null, Cancel);

        // Assert
        result.Error.Should().Be(AuthErrors.InvalidToken);
        forOtherProfile.Error.Should().Be(AuthErrors.InvalidToken);
    }

    /// <summary>Verifies that no token is issued for a sign-in that is unknown, revoked, or past its end.</summary>
    [Fact]
    public async Task Issue_SignInNotActive_IsRefused()
    {
        // Arrange
        var unknown = Guid.CreateVersion7();
        var ended = _signIn with { Id = Guid.CreateVersion7(), ExpiresAt = _start };
        _store.GetAsync(ended.Id, Arg.Any<CancellationToken>()).Returns(ended);

        // Act
        var forUnknown = await _service.IssueAsync(_itemId, Guid.CreateVersion7(), unknown, null, Cancel);
        var forEnded = await _service.IssueAsync(_itemId, Guid.CreateVersion7(), ended.Id, null, Cancel);

        // Assert
        forUnknown.Error.Should().Be(AuthErrors.InvalidToken);
        forEnded.Error.Should().Be(AuthErrors.InvalidToken);
    }
}
