// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Server;

namespace Stratos.Sdk.Tests.Server;

/// <summary>Tests the setup link a new server shows as a QR code (AUTH-08.1): its form, its round trip, and hostile input.</summary>
public sealed class SetupLinkTests
{
    private const string Address = "https://media.example.org";
    private const string Key = "11qYAYKxCrfVS_7TyWQHOg7hcvPapiMlrwIaaPcHURo";
    private const string Code = "ABCDEFGHJK23";
    private static readonly Guid _serverId = Guid.Parse("0199c1a0-0000-7000-8000-0000000000aa");

    private static readonly string _valid = $"{Address}/setup#v=1&server={_serverId:D}&key={Key}&code={Code}";

    /// <summary>Verifies that a link written and read again gives the same facts.</summary>
    /// <param name="address">A server address of each kind a link carries.</param>
    [Theory]
    [InlineData("https://media.example.org")]
    [InlineData("http://192.168.1.20:8790")]
    [InlineData("http://[fd00::20]:8790")]
    [InlineData("https://example.org/stratos")]
    public void Format_ThenTryParse_GivesTheSameLink(string address)
    {
        // Arrange
        var link = SetupLink.Create(address, _serverId, Key, Code);

        // Act
        var read = SetupLink.TryParse(link.Format(), out var parsed, out var error);

        // Assert
        read.Should().BeTrue();
        error.Should().Be(SetupLinkError.None);
        parsed!.Address.Should().Be(address);
        parsed.ServerId.Should().Be(_serverId);
        parsed.PublicKey.Should().Be(Key);
        parsed.Code.Should().Be(Code);
    }

    /// <summary>Verifies that the code and the key travel only in the fragment, never in the path or a query.</summary>
    [Fact]
    public void Format_AnyLink_PutsTheCodeAndTheKeyInTheFragmentOnly()
    {
        // Act
        var text = SetupLink.Create(Address, _serverId, Key, Code).Format();

        // Assert
        text.Should().Be(_valid);
        var uri = new Uri(text);
        uri.Query.Should().BeEmpty();
        uri.AbsolutePath.Should().Be("/setup");
        uri.GetLeftPart(UriPartial.Path).Should().NotContainAny(Code, Key);
        uri.Fragment.Should().Contain(Code).And.Contain(Key);
    }

    /// <summary>Verifies that the description of a link leaves the setup code out.</summary>
    [Fact]
    public void ToString_AnyLink_LeavesTheCodeOut()
    {
        // Act
        var text = SetupLink.Create(Address, _serverId, Key, Code).ToString();

        // Assert
        text.Should().Contain(Address).And.NotContain(Code);
    }

    /// <summary>Verifies that the address is brought into the form a link carries.</summary>
    /// <param name="written">The address as configured.</param>
    /// <param name="expected">The address in the link.</param>
    [Theory]
    [InlineData("https://Media.Example.org/", "https://media.example.org")]
    [InlineData("https://media.example.org:443", "https://media.example.org")]
    [InlineData("http://192.168.1.20:8790/", "http://192.168.1.20:8790")]
    [InlineData("https://example.org/stratos/", "https://example.org/stratos")]
    public void Create_AddressNotInNormalForm_NormalizesIt(string written, string expected)
    {
        // Act
        var link = SetupLink.Create(written, _serverId, Key, Code);

        // Assert
        link.Address.Should().Be(expected);
    }

    /// <summary>Verifies that each field left out makes the text no setup link, with a typed reason and no exception.</summary>
    /// <param name="field">The field left out.</param>
    [Theory]
    [InlineData("v")]
    [InlineData("server")]
    [InlineData("key")]
    [InlineData("code")]
    public void TryParse_FieldMissing_IsRefusedAsMalformed(string field)
    {
        // Arrange
        var fields = new[] { "v=1", $"server={_serverId:D}", $"key={Key}", $"code={Code}" }
            .Where(each => !each.StartsWith(field + "=", StringComparison.Ordinal));
        var text = $"{Address}/setup#{string.Join('&', fields)}";

        // Act
        var read = SetupLink.TryParse(text, out var link, out var error);

        // Assert
        read.Should().BeFalse();
        link.Should().BeNull();
        error.Should().Be(SetupLinkError.Malformed);
    }

    /// <summary>Verifies that the fragment must hold exactly the fields of version 1, each once, and that their order does not matter.</summary>
    /// <param name="fragment">The fragment after <c>#</c>.</param>
    /// <param name="expected">The expected outcome.</param>
    [Theory]
    [InlineData($"code={Code}&key={Key}&server=0199c1a0-0000-7000-8000-0000000000aa&v=1", SetupLinkError.None)]
    [InlineData($"v=1&v=1&server=0199c1a0-0000-7000-8000-0000000000aa&key={Key}&code={Code}", SetupLinkError.Malformed)]
    [InlineData($"v=1&server=0199c1a0-0000-7000-8000-0000000000aa&key={Key}&code={Code}&extra=1", SetupLinkError.Malformed)]
    [InlineData($"v=1&server=0199c1a0-0000-7000-8000-0000000000aa&key={Key}&code={Code}&", SetupLinkError.Malformed)]
    [InlineData($"v=1&server=0199c1a0-0000-7000-8000-0000000000aa&key={Key}&={Code}", SetupLinkError.Malformed)]
    [InlineData("", SetupLinkError.Malformed)]
    [InlineData($"v=2&server=0199c1a0-0000-7000-8000-0000000000aa&key={Key}&code={Code}", SetupLinkError.UnsupportedVersion)]
    [InlineData("v=2&anything=else", SetupLinkError.UnsupportedVersion)]
    [InlineData($"v=01&server=0199c1a0-0000-7000-8000-0000000000aa&key={Key}&code={Code}", SetupLinkError.UnsupportedVersion)]
    public void TryParse_Fragment_IsReadStrictly(string fragment, SetupLinkError expected)
    {
        // Act
        var read = SetupLink.TryParse($"{Address}/setup#{fragment}", out _, out var error);

        // Assert
        read.Should().Be(expected == SetupLinkError.None);
        error.Should().Be(expected);
    }

    /// <summary>Verifies that a server ID that is not a UUID in its usual form, or is empty, is refused.</summary>
    /// <param name="server">The server field.</param>
    [Theory]
    [InlineData("")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("0199c1a000007000800000000000aa")]
    [InlineData("{0199c1a0-0000-7000-8000-0000000000aa}")]
    [InlineData("0199c1a0-0000-7000-8000-0000000000aa0")]
    [InlineData("not-a-guid")]
    public void TryParse_BadServerId_IsRefused(string server)
    {
        // Act
        var read = SetupLink.TryParse($"{Address}/setup#v=1&server={server}&key={Key}&code={Code}", out _, out var error);

        // Assert
        read.Should().BeFalse();
        error.Should().Be(SetupLinkError.InvalidServerId);
    }

    /// <summary>Verifies that a key of 31 or 33 bytes, padding, standard base64, or a non-canonical spelling is refused.</summary>
    /// <param name="key">The key field.</param>
    [Theory]
    [InlineData("11qYAYKxCrfVS_7TyWQHOg7hcvPapiMlrwIaaPcHUQ")]
    [InlineData("11qYAYKxCrfVS_7TyWQHOg7hcvPapiMlrwIaaPcHURoAAA")]
    [InlineData("11qYAYKxCrfVS_7TyWQHOg7hcvPapiMlrwIaaPcHURo=")]
    [InlineData("11qYAYKxCrfVS/7TyWQHOg7hcvPapiMlrwIaaPcHURo")]
    [InlineData("11qYAYKxCrfVS_7TyWQHOg7hcvPapiMlrwIaaPcHURp")]
    [InlineData("")]
    public void TryParse_BadPublicKey_IsRefused(string key)
    {
        // Act
        var read = SetupLink.TryParse($"{Address}/setup#v=1&server={_serverId:D}&key={key}&code={Code}", out _, out var error);

        // Assert
        read.Should().BeFalse();
        error.Should().Be(SetupLinkError.InvalidPublicKey);
    }

    /// <summary>Verifies that a code of the wrong length, with look-alikes, lower case, or dashes is refused.</summary>
    /// <param name="code">The code field.</param>
    [Theory]
    [InlineData("ABCDEFGHJK2")]
    [InlineData("ABCDEFGHJK234")]
    [InlineData("ABCDEFGHJK21")]
    [InlineData("ABCDEFGHJK2O")]
    [InlineData("abcdefghjk23")]
    [InlineData("ABCD-EFGH-JK23")]
    [InlineData("")]
    public void TryParse_BadCode_IsRefused(string code)
    {
        // Act
        var read = SetupLink.TryParse($"{Address}/setup#v=1&server={_serverId:D}&key={Key}&code={code}", out _, out var error);

        // Assert
        read.Should().BeFalse();
        error.Should().Be(SetupLinkError.InvalidCode);
    }

    /// <summary>
    /// Verifies that a configured address with a character outside RFC 3986's unreserved characters and sub-delims (plus
    /// <c>:</c> and <c>/</c>) is refused, instead of being escaped into a link that the parser would then refuse.
    /// </summary>
    /// <param name="address">A configured address, such as a <c>Stratos:PublicUrl</c>.</param>
    [Theory]
    [InlineData("https://media.example.org/a<b>")]
    [InlineData("https://media.example.org/a\"b")]
    [InlineData("https://media.example.org/a b")]
    [InlineData("https://media.example.org/a{b}")]
    [InlineData("https://media.example.org/a|b")]
    [InlineData("https://media.example.org/a^b")]
    [InlineData("https://media.example.org/a`b")]
    [InlineData("https://media.example.org/a]b")]
    [InlineData("https://media<.example.org")]
    public void TryNormalizeAddress_CharacterUriWouldEscape_IsRefused(string address)
    {
        // Act
        var accepted = SetupLink.TryNormalizeAddress(address, out var normalized);

        // Assert
        accepted.Should().BeFalse();
        normalized.Should().BeNull();
    }

    /// <summary>Verifies that every character RFC 3986 allows unescaped in a path is accepted, and the link made from it parses.</summary>
    [Fact]
    public void Create_PathWithSubDelims_RoundTrips()
    {
        // Arrange
        var link = SetupLink.Create("https://media.example.org/a-b._~!$&'()*+,;=:c", _serverId, Key, Code);

        // Act
        var parsed = SetupLink.TryParse(link.Format(), out var read);

        // Assert
        parsed.Should().BeTrue();
        read!.Address.Should().Be(link.Address);
    }

    /// <summary>Verifies that serializing a link to JSON leaves the setup code out.</summary>
    [Fact]
    public void Serialize_AnyLink_LeavesTheCodeOut()
    {
        // Arrange
        var link = SetupLink.Create(Address, _serverId, Key, Code);

        // Act
        var json = System.Text.Json.JsonSerializer.Serialize(link);

        // Assert
        json.Should().Contain(Key).And.NotContain(Code);
    }

    /// <summary>Verifies that an address a phone must not open, or one not written in its normal form, is refused.</summary>
    /// <param name="address">The part before <c>/setup</c>.</param>
    [Theory]
    [InlineData("javascript:alert(1)//")]
    [InlineData("file:///etc")]
    [InlineData("ftp://media.example.org")]
    [InlineData("stratos://media.example.org")]
    [InlineData("https://user:secret@media.example.org")]
    [InlineData("https://media.example.org/a/../b")]
    [InlineData("https://media.example.org/./b")]
    [InlineData("https://media.example.org/%2e%2e")]
    [InlineData("https://media.example.org/x?y=1")]
    [InlineData("https:media.example.org")]
    [InlineData("https://Media.Example.org")]
    [InlineData("https://media.example.org/")]
    [InlineData("https://media.example.org:443")]
    [InlineData("https:\\\\media.example.org")]
    [InlineData("//media.example.org")]
    [InlineData("https://media.example.org/a<b>")]
    [InlineData("https://media.example.org/a\"b")]
    [InlineData("https://media.example.org/a{b}")]
    [InlineData("https://media.example.org/a|b")]
    [InlineData("https://media.example.org/a^b")]
    [InlineData("https://media.example.org/a`b")]
    [InlineData("https://media.example.org/[b]")]
    [InlineData("")]
    public void TryParse_BadAddress_IsRefused(string address)
    {
        // Act
        var read = SetupLink.TryParse($"{address}/setup#v=1&server={_serverId:D}&key={Key}&code={Code}", out var link, out var error);

        // Assert
        read.Should().BeFalse();
        link.Should().BeNull();
        error.Should().Be(SetupLinkError.InvalidAddress);
    }

    /// <summary>Verifies that texts that are no setup link at all are refused with their reason.</summary>
    /// <param name="text">The scanned text.</param>
    /// <param name="expected">The reason.</param>
    [Theory]
    [InlineData(null, SetupLinkError.Empty)]
    [InlineData("", SetupLinkError.Empty)]
    [InlineData("https://media.example.org/setup", SetupLinkError.NotASetupLink)]
    [InlineData("https://media.example.org/other#v=1", SetupLinkError.NotASetupLink)]
    [InlineData("https://media.example.org/setup?code=ABCDEFGHJK23", SetupLinkError.NotASetupLink)]
    [InlineData("https://media.example.org/setup #v=1", SetupLinkError.InvalidCharacters)]
    [InlineData("https://media.example.org/setup#v=1\n", SetupLinkError.InvalidCharacters)]
    [InlineData("https://media.example.org/setup#v=1\u0000", SetupLinkError.InvalidCharacters)]
    [InlineData("https://m\u00e9di\u0430.example.org/setup#v=1", SetupLinkError.InvalidCharacters)]
    [InlineData("stratos://device-sign-in?server=0199c1a0-0000-7000-8000-0000000000aa#BCDF-GHJK", SetupLinkError.NotASetupLink)]
    public void TryParse_NotASetupLink_IsRefusedWithItsReason(string? text, SetupLinkError expected)
    {
        // Act
        var read = SetupLink.TryParse(text, out var link, out var error);

        // Assert
        read.Should().BeFalse();
        link.Should().BeNull();
        error.Should().Be(expected);
    }

    /// <summary>Verifies that a very long text is refused before it is read.</summary>
    [Fact]
    public void TryParse_VeryLongText_IsRefusedAsTooLong()
    {
        // Arrange
        var text = _valid + "&" + new string('a', SetupLink.MaxLength);

        // Act
        var read = SetupLink.TryParse(text, out _, out var error);

        // Assert
        read.Should().BeFalse();
        error.Should().Be(SetupLinkError.TooLong);
    }

    /// <summary>Verifies that a link cannot be made from values that would not read back.</summary>
    [Fact]
    public void Create_InvalidValues_Throw()
    {
        // Act
        var badAddress = () => SetupLink.Create("javascript:alert(1)", _serverId, Key, Code);
        var emptyId = () => SetupLink.Create(Address, Guid.Empty, Key, Code);
        var badKey = () => SetupLink.Create(Address, _serverId, "short", Code);
        var badCode = () => SetupLink.Create(Address, _serverId, Key, "ABCD-EFGH-JK23");

        // Assert
        badAddress.Should().Throw<ArgumentException>().WithParameterName("address");
        emptyId.Should().Throw<ArgumentException>().WithParameterName("serverId");
        badKey.Should().Throw<ArgumentException>().WithParameterName("publicKey");
        badCode.Should().Throw<ArgumentException>().WithParameterName("code");
    }
}
