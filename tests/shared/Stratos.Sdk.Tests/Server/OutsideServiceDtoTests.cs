// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Server;

namespace Stratos.Sdk.Tests.Server;

/// <summary>Tests the wire form of the outside-service contract.</summary>
public sealed class OutsideServiceDtoTests
{
    /// <summary>Verifies that optional purpose fields are omitted when there is no value.</summary>
    [Fact]
    public void Serialize_WithoutPurpose_OmitsPurposeFields()
    {
        var service = new OutsideServiceDto("plugin", "Plugin service", false, []);

        JsonSnapshot.ShouldMatch(service, """
            { "key": "plugin", "name": "Plugin service", "enabled": false, "hosts": [] }
            """);
    }

    /// <summary>Verifies that purpose keys and fallback text are included in the wire form.</summary>
    [Fact]
    public void Serialize_WithPurpose_IncludesPurposeFields()
    {
        var service = new OutsideServiceDto("tmdb", "TMDb", true, ["api.themoviedb.org"])
        {
            PurposeKey = "metadata.tmdb",
            Purpose = "Looks up film and series metadata.",
        };

        JsonSnapshot.ShouldMatch(service, """
            {
              "key": "tmdb",
              "name": "TMDb",
              "enabled": true,
              "hosts": ["api.themoviedb.org"],
              "purposeKey": "metadata.tmdb",
              "purpose": "Looks up film and series metadata."
            }
            """);
    }
}
