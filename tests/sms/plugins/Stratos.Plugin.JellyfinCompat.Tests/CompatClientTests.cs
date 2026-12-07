// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Http;
using Stratos.Plugin.JellyfinCompat.Endpoints;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>Tests reading the client application from a request's headers, for the unknown-route log.</summary>
public sealed class CompatClientTests
{
    /// <summary>Verifies that the client and its version are read from either Jellyfin header and that nothing else of the header is kept.</summary>
    /// <param name="header">The header name.</param>
    /// <param name="value">The header value.</param>
    /// <param name="name">The expected client name.</param>
    /// <param name="version">The expected client version.</param>
    [Theory]
    [InlineData("Authorization", "MediaBrowser Client=\"Jellyfin Android TV\", Device=\"TV\", DeviceId=\"1\", Version=\"0.19.4\", Token=\"t0ken\"", "Jellyfin Android TV", "0.19.4")]
    [InlineData("X-Emby-Authorization", "MediaBrowser Token=\"t0ken\", Client=\"Jellyfin%20Web\", Version=\"10.11.0\"", "Jellyfin Web", "10.11.0")]
    [InlineData("Authorization", "MediaBrowser MyClient=\"wrong\", client=\"Tizen\"", "Tizen", "")]
    public void From_JellyfinHeader_ReadsClientAndVersionOnly(string header, string value, string name, string version)
    {
        // Arrange
        var headers = new HeaderDictionary { [header] = value };

        // Act
        var client = CompatClient.From(headers);

        // Assert
        client.Should().Be(new CompatClient(name, version));
        client.ToString().Should().NotContain("t0ken");
    }

    /// <summary>Verifies the fallbacks: the user agent, then <c>unknown</c>; a bearer token is not a client name.</summary>
    [Fact]
    public void From_NoJellyfinHeader_FallsBackToTheUserAgent()
    {
        // Arrange
        var withAgent = new HeaderDictionary { ["Authorization"] = "Bearer abc", ["User-Agent"] = "okhttp/4.12" };

        // Act + Assert
        CompatClient.From(withAgent).Should().Be(new CompatClient("okhttp/4.12", string.Empty));
        CompatClient.From(new HeaderDictionary()).Should().Be(new CompatClient("unknown", string.Empty));
    }

    /// <summary>Verifies that a value from a request cannot break a log line: control characters become spaces and the length is bounded.</summary>
    [Fact]
    public void Clean_ControlCharactersAndLongValues_AreMadeSafe()
    {
        // Act
        var cleaned = CompatClient.Clean("a%0D%0Ab\tc" + new string('x', 500), 20);

        // Assert
        cleaned.Should().Be("a  b c" + new string('x', 14));
    }

    /// <summary>Verifies that line and paragraph separators, which are not control characters, cannot start a forged log line either.</summary>
    [Fact]
    public void Clean_UnicodeLineSeparators_BecomeSpaces()
    {
        CompatClient.Clean("a\u2028b\u2029c\u0085d").Should().Be("a b c d");
    }

    /// <summary>
    /// Verifies that only the names of parameters with a value are listed: a parameter without <c>=</c> is text
    /// the client chose, possibly a token, and stays out of the log.
    /// </summary>
    /// <param name="query">The raw query string.</param>
    /// <param name="expected">The names that may be logged.</param>
    [Theory]
    [InlineData("?api_key=s3cret&fields=a", "api_key,fields")]
    [InlineData("?s3cret-token&fields=a", "fields")]
    [InlineData("?=s3cret&&a=", "a")]
    [InlineData("", "")]
    public void ParameterNames_Query_ListsOnlyNamesWithAValue(string query, string expected)
    {
        CompatClient.ParameterNames(query).Should().Be(expected);
    }

    /// <summary>
    /// Verifies that a path is logged in its shape only: identifiers and tokens become placeholders, and nothing
    /// after a segment that carries credentials is kept (SEC-02.R1, A.3.2).
    /// </summary>
    /// <param name="path">The request path.</param>
    /// <param name="expected">What may be logged.</param>
    [Theory]
    [InlineData("/Plugins/Unknown/Configuration", "/Plugins/Unknown/Configuration")]
    [InlineData("/Items/0199c1a0000070008000000000000010/Images/Primary/0", "/Items/{id}/Images/Primary/0")]
    [InlineData("/Items/0199c1a0-0000-7000-8000-000000000010/Similar", "/Items/{id}/Similar")]
    [InlineData("/Sessions/4f2a9c1e0b7d4e3fa1c2d3e4f5a6b7c8/Playing", "/Sessions/{id}/Playing")]
    [InlineData("/Auth/Keys/session_token_xyz123/Revoke", "/Auth/Keys/{redacted}/{redacted}")]
    [InlineData("/socket/eyJhbGciOiJFZERTQSJ9.eyJzdWIiOiIxIn0", "/socket/{redacted}")]
    [InlineData("/Users/abc/x/eyJhbGciOiJFZERTQSJ9.eyJzdWIiOiIxIn0.c2ln", "/Users/abc/x/{redacted}")]
    [InlineData("/Shows/NextUp", "/Shows/NextUp")]
    [InlineData("/Videos/12/stream.mkv", "/Videos/12/stream.mkv")]
    [InlineData("", "")]
    public void PathForLog_Path_KeepsTheShapeWithoutCredentials(string path, string expected)
    {
        CompatClient.PathForLog(path).Should().Be(expected);
    }
}
