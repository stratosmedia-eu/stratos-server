// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Progress;

namespace Stratos.Sdk.Tests.Progress;

/// <summary>
/// Snapshot tests for the progress contracts.
/// </summary>
public sealed class ProgressDtoTests
{
    private static readonly Guid _itemId = Guid.Parse("0199c1a0-0000-7000-8000-000000000023");

    /// <summary>
    /// Verifies the wire form of a progress report, which matches the fields in api-conventions.md.
    /// </summary>
    [Fact]
    public void Serialize_ProgressReport_MatchesSnapshot()
    {
        // Assert
        JsonSnapshot.ShouldMatch(new ProgressReport(_itemId, 1_234_567, true), """
            { "itemId": "0199c1a0-0000-7000-8000-000000000023", "positionMs": 1234567, "isPaused": true }
            """);
    }

    /// <summary>
    /// Verifies the wire form of user item data, with and without a last-played time.
    /// </summary>
    [Fact]
    public void Serialize_UserItemData_MatchesSnapshot()
    {
        // Arrange
        var lastPlayedAt = new DateTimeOffset(2026, 10, 9, 21, 30, 0, TimeSpan.Zero);

        // Assert
        JsonSnapshot.ShouldMatch(new UserItemDataDto(0, true, lastPlayedAt), """
            { "positionMs": 0, "isPlayed": true, "lastPlayedAt": "2026-10-09T21:30:00Z" }
            """);
        JsonSnapshot.ShouldMatch(new UserItemDataDto(90_000, false), """{ "positionMs": 90000, "isPlayed": false }""");
    }
}
