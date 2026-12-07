// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Tests.Configuration;

/// <summary>The <c>Stratos:PublicUrl</c> setting (AUTH-08.2): empty or an address a setup link can carry.</summary>
public sealed class PublicUrlTests
{
    /// <summary>Verifies that an empty setting and plain http or https addresses are accepted.</summary>
    /// <param name="publicUrl">The setting.</param>
    [Theory]
    [InlineData("")]
    [InlineData("https://media.example.org")]
    [InlineData("https://media.example.org/stratos/")]
    [InlineData("http://192.168.1.20:8790")]
    public void Validate_EmptyOrPlainAddress_Succeeds(string publicUrl)
    {
        var result = new StratosOptionsSetup().Validate(null, new StratosOptions { PublicUrl = publicUrl });

        result.Succeeded.Should().BeTrue();
    }

    /// <summary>Verifies that an address a phone must not open, or with user name, query or fragment, stops the start with the setting's name.</summary>
    /// <param name="publicUrl">The setting.</param>
    [Theory]
    [InlineData("media.example.org")]
    [InlineData("ftp://media.example.org")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:secret@media.example.org")]
    [InlineData("https://media.example.org/?a=1")]
    [InlineData("https://media.example.org/#x")]
    [InlineData(" https://media.example.org")]
    public void Validate_BadAddress_NamesTheSetting(string publicUrl)
    {
        var result = new StratosOptionsSetup().Validate(null, new StratosOptions { PublicUrl = publicUrl });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Stratos:PublicUrl");
    }
}
