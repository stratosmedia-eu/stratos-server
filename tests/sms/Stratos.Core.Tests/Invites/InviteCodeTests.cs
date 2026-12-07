// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Invites;
using Stratos.Sdk.Invites;

namespace Stratos.Core.Tests.Invites;

/// <summary>Tests the invite code and the invite's status (PROF-01).</summary>
public sealed class InviteCodeTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies the code's form (three groups of four from the alphabet) and that every code is new.</summary>
    [Fact]
    public void New_TwoCodes_HaveTheFormAndDiffer()
    {
        // Act
        var (first, firstHash) = InviteCode.New();
        var (second, _) = InviteCode.New();

        // Assert
        first.Should().MatchRegex("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$");
        first.Should().NotBe(second);
        InviteCode.Hash(first).Should().Equal(firstHash);
    }

    /// <summary>Verifies that dashes, spaces and case do not matter when the code is typed.</summary>
    [Fact]
    public void Hash_TypedDifferently_IsTheSame()
    {
        // Arrange
        var (code, hash) = InviteCode.New();

        // Act
        var typed = InviteCode.Hash(" " + code.Replace("-", " ", StringComparison.Ordinal).ToLowerInvariant() + " ");

        // Assert
        typed.Should().Equal(hash);
    }

    /// <summary>Verifies that text which cannot be a code gets no hash.</summary>
    /// <param name="typed">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABCD-EFGH-JKL")]
    [InlineData("ABCD-EFGH-JKLMN")]
    [InlineData("ABCD-EFGH-JKL0")]
    [InlineData("ABCD-EFGH-JKLM-ABCD-EFGH-JKLM-ABCD")]
    public void Hash_NotACode_IsNull(string? typed)
    {
        // Act & Assert
        InviteCode.Hash(typed).Should().BeNull();
    }

    /// <summary>Verifies the status: redeemed and revoked win over expired; pending until the expiry.</summary>
    [Fact]
    public void StatusAt_EachState_IsReported()
    {
        // Arrange
        var invite = new Invite(Guid.CreateVersion7(), [1], false, false, [], 5, true, null, null, _now, _now.AddDays(7));

        // Act & Assert
        invite.StatusAt(_now).Should().Be(InviteStatus.Pending);
        invite.StatusAt(_now.AddDays(7)).Should().Be(InviteStatus.Expired);
        (invite with { RevokedAt = _now }).StatusAt(_now.AddDays(8)).Should().Be(InviteStatus.Revoked);
        (invite with { RedeemedAt = _now }).StatusAt(_now.AddDays(8)).Should().Be(InviteStatus.Redeemed);
        invite.ToDto(_now).LibraryIds.Should().BeEmpty();
        (invite with { HasAllLibraries = true }).ToDto(_now).LibraryIds.Should().BeNull();
    }
}
