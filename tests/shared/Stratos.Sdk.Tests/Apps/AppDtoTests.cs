// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Apps;
using Stratos.Sdk.Store;

namespace Stratos.Sdk.Tests.Apps;

/// <summary>Snapshot tests for the Apps section contract (APPS-01).</summary>
public sealed class AppDtoTests
{
    /// <summary>Verifies the wire form of an app: camel-case tier and clients, and the store it came from.</summary>
    [Fact]
    public void Serialize_AppFromTheOfficialStore_MatchesSnapshot()
    {
        // Arrange
        var app = new AppDto(
            "trivia",
            "Trivia",
            "1.2.0",
            AppTier.Mini,
            [AppClient.Smp, AppClient.SmpTvWeb],
            new PackageStoreDto(new Guid("01990000-0000-7000-8000-000000000001"), "Orbit", IsOfficial: true));

        // Assert
        JsonSnapshot.ShouldMatch(app, """
            {
              "id": "trivia",
              "name": "Trivia",
              "version": "1.2.0",
              "tier": "mini",
              "clients": [
                "smp",
                "smpTvWeb"
              ],
              "store": {
                "id": "01990000-0000-7000-8000-000000000001",
                "name": "Orbit",
                "isOfficial": true
              }
            }
            """);
    }
}
