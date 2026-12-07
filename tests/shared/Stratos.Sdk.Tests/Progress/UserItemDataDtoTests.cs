// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Sdk.Progress;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Progress;

/// <summary>Tests for <see cref="UserItemDataDto"/>: the watchlist flag is written only when the item is on the list (PROG-06).</summary>
public sealed class UserItemDataDtoTests
{
    /// <summary>Verifies that <c>inWatchlist</c> is written as <c>true</c> when the item is on the list.</summary>
    [Fact]
    public void Serialize_OnWatchlist_WritesInWatchlistTrue()
    {
        // Act
        var json = JsonSerializer.Serialize(new UserItemDataDto(0, false, null, true), StratosJson.Options);

        // Assert
        json.Should().Contain("\"inWatchlist\":true");
    }

    /// <summary>Verifies that <c>inWatchlist</c> is left out when the item is not on the list, so existing payloads do not change.</summary>
    [Fact]
    public void Serialize_NotOnWatchlist_OmitsInWatchlist()
    {
        // Act
        var json = JsonSerializer.Serialize(new UserItemDataDto(5000, false), StratosJson.Options);

        // Assert
        json.Should().NotContain("inWatchlist");
    }
}
