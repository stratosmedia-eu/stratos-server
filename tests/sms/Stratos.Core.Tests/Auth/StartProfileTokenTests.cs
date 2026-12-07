// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Auth.SignIns.Commands;
using Stratos.Core.Ids;
using Stratos.Core.Tests.Accounts.Commands;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Tests.Auth;

/// <summary>
/// The start token of "start in this profile" (GAPS #126): issued once with the PIN, then it opens that profile on that
/// sign-in in place of the PIN, and it ends with a PIN change. In-memory account repository and token store.
/// </summary>
public sealed class StartProfileTokenTests
{
    private const string Pin = "4821";
    private static readonly DateTimeOffset _start = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemoryAccountRepository _accounts = new();
    private readonly FixedTimeProvider _time = new(_start);
    private readonly IPinHasher _pins = Substitute.For<IPinHasher>();
    private readonly ISignInStore _signIns = Substitute.For<ISignInStore>();
    private readonly InMemoryStartTokens _tokens = new();
    private readonly PinAttempts _attempts;
    private readonly UuidV7Generator _ids;
    private readonly Guid _signInId = Guid.CreateVersion7();

    /// <summary>Creates a PIN hasher whose hash of a PIN is a prefix plus the PIN, and a sign-in store that accepts every choice.</summary>
    public StartProfileTokenTests()
    {
        _ids = new(_time);
        _attempts = new(_time);
        _signIns.SetProfileAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        _signIns.DetachProfileAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);
        _pins.Hash(Arg.Any<string>(), Arg.Any<string?>())
            .Returns(call => new PinHashResult(call.ArgAt<string?>(1) ?? "key-" + Guid.CreateVersion7(), "pin:" + call.ArgAt<string>(0)));
        _pins.Verify(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(call => call.ArgAt<string>(1) == "pin:" + call.ArgAt<string>(0));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private ProfileSignIns ProfileSignIns => new(_signIns, new RevokedSignIns(_time), _time, _tokens);

    private VerifyProfilePinHandler Check => new(_accounts, _pins, _attempts);

    private IssueStartProfileTokenHandler Issue => new(_accounts, _tokens, Check, _time);

    private SwitchProfileHandler Switch => new(_accounts, _signIns, Check, ProfileSignIns, _tokens, _attempts);

    private SetProfilePinHandler SetPin => new(_accounts, _pins, _attempts, ProfileSignIns, _time);

    /// <summary>Verifies the whole path: the right PIN gives a token bound to the sign-in, and the token alone then opens the profile.</summary>
    [Fact]
    public async Task Issue_RightPin_TokenOpensTheProfileWithoutThePin()
    {
        // Arrange
        var (account, kid) = await SeedAsync();

        // Act
        var issued = await Issue.HandleAsync(account.Id, _signInId, new StartProfileRequest(kid.Id, Pin), Cancel);
        var opened = await Switch.HandleAsync(account.Id, _signInId, new SwitchProfileRequest(kid.Id, StartToken: issued.Value), Cancel);

        // Assert
        issued.IsSuccess.Should().BeTrue();
        issued.Value.Should().HaveLength(43);
        _tokens.Rows[_signInId].ProfileId.Should().Be(kid.Id);
        _tokens.Rows[_signInId].TokenHash.Should().Equal(RefreshTokenSecret.Hash(issued.Value), "only the hash is stored");
        opened.IsSuccess.Should().BeTrue();
        opened.Value.ProfileId.Should().Be(kid.Id);
    }

    /// <summary>Verifies that a wrong PIN gives no token and counts toward the lock, as any wrong PIN does.</summary>
    [Fact]
    public async Task Issue_WrongPin_IsRefusedAndCounted()
    {
        // Arrange
        var (account, kid) = await SeedAsync();

        // Act
        var results = new List<string>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            results.Add((await Issue.HandleAsync(account.Id, _signInId, new StartProfileRequest(kid.Id, "0000"), Cancel)).Error.Code);
        }

        // Assert
        results.Take(4).Should().AllBe(PinErrors.Incorrect.Code);
        results[4].Should().Be(PinErrors.Locked.Code);
        _tokens.Rows.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies the binding: the token does not open the profile on another sign-in, does not open another profile, a wrong
    /// or overlong token is a wrong PIN, and none of these count toward the PIN lock.
    /// </summary>
    [Fact]
    public async Task Switch_TokenOfOtherSignInOrProfileOrWrong_IsAWrongPinWithoutLocking()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var admin = account.Profiles.Single(each => each.IsAccountAdmin);
        var token = (await Issue.HandleAsync(account.Id, _signInId, new StartProfileRequest(kid.Id, Pin), Cancel)).Value;

        // Act
        var answers = new List<string>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            answers.Add((await Switch.HandleAsync(account.Id, Guid.CreateVersion7(), new SwitchProfileRequest(kid.Id, StartToken: token), Cancel)).Error.Code);
            answers.Add((await Switch.HandleAsync(account.Id, _signInId, new SwitchProfileRequest(admin.Id, StartToken: token), Cancel)).Error.Code);
            answers.Add((await Switch.HandleAsync(account.Id, _signInId, new SwitchProfileRequest(kid.Id, StartToken: token[..^1] + (token[^1] == 'A' ? 'B' : 'A')), Cancel)).Error.Code);
            answers.Add((await Switch.HandleAsync(account.Id, _signInId, new SwitchProfileRequest(kid.Id, StartToken: new string('a', 500)), Cancel)).Error.Code);
        }

        var stillOpens = await Switch.HandleAsync(account.Id, _signInId, new SwitchProfileRequest(kid.Id, StartToken: token), Cancel);
        var pinStillWorks = await Check.HandleAsync(account.Id, kid.Id, Pin, Cancel);

        // Assert
        answers.Should().AllBe(PinErrors.Incorrect.Code);
        stillOpens.IsSuccess.Should().BeTrue();
        pinStillWorks.IsSuccess.Should().BeTrue("wrong start tokens are no PIN guesses");
    }

    /// <summary>Verifies that changing the profile's PIN ends its start token: the next start is refused as a wrong PIN.</summary>
    [Fact]
    public async Task Switch_AfterPinChange_TokenNoLongerWorks()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var token = (await Issue.HandleAsync(account.Id, _signInId, new StartProfileRequest(kid.Id, Pin), Cancel)).Value;

        // Act
        (await SetPin.HandleAsync(account.Id, kid.Id, "13572468", Cancel)).IsSuccess.Should().BeTrue();
        var opened = await Switch.HandleAsync(account.Id, _signInId, new SwitchProfileRequest(kid.Id, StartToken: token), Cancel);

        // Assert
        _tokens.Rows.Should().BeEmpty();
        opened.Error.Should().Be(PinErrors.Incorrect);
    }

    /// <summary>
    /// Verifies the stamp (security review of S2): a token issued under the old PIN is refused even when the PIN change's
    /// clean-up has not removed it yet, here simulated by changing the PIN hash in the repository without the clean-up.
    /// </summary>
    [Fact]
    public async Task Switch_PinChangedBeforeCleanUp_TokenIsRefusedByItsStamp()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var token = (await Issue.HandleAsync(account.Id, _signInId, new StartProfileRequest(kid.Id, Pin), Cancel)).Value;
        var stored = (await _accounts.GetByIdAsync(account.Id, Cancel))!;
        var changed = stored.Profiles.Single(each => each.Id == kid.Id).WithPin("pin:9999", "key-new", _start);
        (await _accounts.UpdateAsync(stored.WithProfiles(stored.Profiles.Select(each => each.Id == kid.Id ? changed : each), _start).Value, Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var opened = await Switch.HandleAsync(account.Id, _signInId, new SwitchProfileRequest(kid.Id, StartToken: token), Cancel);

        // Assert
        _tokens.Rows.Should().ContainKey(_signInId, "the clean-up did not run");
        opened.Error.Should().Be(PinErrors.Incorrect);
    }

    /// <summary>Verifies that while PIN entry is locked a start token is refused as locked, as the stored PIN was before (the setting stays).</summary>
    [Fact]
    public async Task Switch_ProfileLocked_TokenIsRefusedAsLocked()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var token = (await Issue.HandleAsync(account.Id, _signInId, new StartProfileRequest(kid.Id, Pin), Cancel)).Value;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await Check.HandleAsync(account.Id, kid.Id, "0000", Cancel);
        }

        // Act
        var opened = await Switch.HandleAsync(account.Id, _signInId, new SwitchProfileRequest(kid.Id, StartToken: token), Cancel);

        // Assert
        opened.Error.Should().Be(PinErrors.Locked);
        _tokens.Rows.Should().ContainKey(_signInId);
    }

    /// <summary>Verifies the other refusals of the issue: a profile of another account, a sign-in that ended, and PROF-12 (no PIN while the account has a kids profile).</summary>
    [Fact]
    public async Task Issue_ForeignProfileEndedSignInOrMissingPin_IsRefused()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var (other, _) = await SeedAsync("other@example.test");
        var (withKids, plain) = await SeedAsync("kids@example.test", kidsProfile: true, pin: null);
        _tokens.Ended.Add(_signInId);

        // Act
        var foreign = await Issue.HandleAsync(other.Id, Guid.CreateVersion7(), new StartProfileRequest(kid.Id, Pin), Cancel);
        var ended = await Issue.HandleAsync(account.Id, _signInId, new StartProfileRequest(kid.Id, Pin), Cancel);
        var required = await Issue.HandleAsync(withKids.Id, Guid.CreateVersion7(), new StartProfileRequest(plain.Id), Cancel);

        // Assert
        foreign.Error.Code.Should().Be("profile.notFound");
        ended.Error.Should().Be(AuthErrors.InvalidToken);
        required.Error.Should().Be(PinErrors.Required);
        _tokens.Rows.Should().BeEmpty();
    }

    /// <summary>Verifies that turning the setting off removes the sign-in's token, so it no longer opens the profile.</summary>
    [Fact]
    public async Task Clear_IssuedToken_NoLongerOpensTheProfile()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var token = (await Issue.HandleAsync(account.Id, _signInId, new StartProfileRequest(kid.Id, Pin), Cancel)).Value;

        // Act
        await new ClearStartProfileTokenHandler(_tokens).HandleAsync(_signInId, Cancel);
        var opened = await Switch.HandleAsync(account.Id, _signInId, new SwitchProfileRequest(kid.Id, StartToken: token), Cancel);

        // Assert
        opened.Error.Should().Be(PinErrors.Incorrect);
    }

    private async Task<(Account Account, Profile Kid)> SeedAsync(string email = "ana@example.test", bool kidsProfile = false, string? pin = Pin)
    {
        var admin = Profile.Create(_ids.NewId(), _ids.NewId(), "Ana", _start, isAccountAdmin: true).Value;
        var kid = Profile.Create(_ids.NewId(), _ids.NewId(), "Mia", _start, isKid: kidsProfile).Value;
        var account = Account.Create(_ids.NewId(), email, "hash:password", false, 2, null, [admin, kid], _start).Value;
        (await _accounts.AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();
        if (pin is not null)
        {
            (await SetPin.HandleAsync(account.Id, kid.Id, pin, Cancel)).IsSuccess.Should().BeTrue();
        }

        return (account, kid);
    }

    private sealed class InMemoryStartTokens : IStartProfileTokenStore
    {
        public Dictionary<Guid, StartProfileToken> Rows { get; } = [];

        public HashSet<Guid> Ended { get; } = [];

        public Task<bool> SetAsync(StartProfileToken token, CancellationToken cancellationToken = default)
        {
            if (Ended.Contains(token.SignInId))
            {
                return Task.FromResult(false);
            }

            Rows[token.SignInId] = token;
            return Task.FromResult(true);
        }

        public Task<StartProfileToken?> FindAsync(Guid signInId, CancellationToken cancellationToken = default) =>
            Task.FromResult(!Ended.Contains(signInId) && Rows.TryGetValue(signInId, out var token) ? token : null);

        public Task DeleteAsync(Guid signInId, CancellationToken cancellationToken = default)
        {
            Rows.Remove(signInId);
            return Task.CompletedTask;
        }

        public Task DeleteForProfileAsync(Guid profileId, CancellationToken cancellationToken = default)
        {
            foreach (var signInId in Rows.Where(each => each.Value.ProfileId == profileId).Select(each => each.Key).ToArray())
            {
                Rows.Remove(signInId);
            }

            return Task.CompletedTask;
        }
    }
}
