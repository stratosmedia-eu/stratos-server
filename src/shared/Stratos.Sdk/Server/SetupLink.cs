// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers;
using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;

namespace Stratos.Sdk.Server;

/// <summary>
/// The link a new server shows as a QR code so that a phone can set it up (AUTH-08, DECISIONS.md D-16), version 1:
/// <c>&lt;address&gt;/setup#v=1&amp;server=&lt;server ID&gt;&amp;key=&lt;public key&gt;&amp;code=&lt;setup code&gt;</c>.
/// </summary>
/// <remarks>
/// <para>
/// The address is an ordinary web address of the server, so a phone without Stratos Server Manager opens the server's
/// own setup page in its browser. Everything else travels in the <b>fragment</b>, which a browser never sends to a
/// server or a proxy, so the setup code and the key reach no request line, no access log, and no <c>Referer</c>.
/// The app is expected to check the server's public key against the key in the link before it sends the code; this is a
/// requirement on the app (SSM-02, a signed fresh challenge), not a guarantee this type gives.
/// </para>
/// <para>
/// <see cref="TryParse(string?, out SetupLink?, out SetupLinkError)"/> is strict: it reads exactly the fields of
/// version 1, each once, in any order, and refuses everything else. A later version gets a new <c>v</c> value; a
/// link of an unknown version is refused, never guessed. <see cref="ToString"/> leaves the code out, so that a link
/// written to a log by mistake gives nothing away; <see cref="Format"/> gives the whole link.
/// </para>
/// </remarks>
public sealed class SetupLink
{
    /// <summary>The version of the link this code writes and reads.</summary>
    public const int Version = 1;

    /// <summary>The path that follows the server's address.</summary>
    public const string Path = "/setup";

    /// <summary>The longest link <see cref="TryParse(string?, out SetupLink?, out SetupLinkError)"/> reads.</summary>
    public const int MaxLength = 512;

    /// <summary>The longest server address a link carries.</summary>
    public const int MaxAddressLength = 256;

    /// <summary>The number of characters of a setup code, without the dashes shown to people.</summary>
    public const int CodeLength = 12;

    /// <summary>The characters of a setup code: upper-case letters and digits without look-alikes (no I, O, 0, 1).</summary>
    public const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>The length of an Ed25519 public key as unpadded base64url (32 bytes).</summary>
    public const int PublicKeyLength = 43;

    private const int PublicKeyBytes = 32;
    private const string VersionField = "v";
    private const string ServerField = "server";
    private const string KeyField = "key";
    private const string CodeField = "code";

    private static readonly SearchValues<char> _codeCharacters = SearchValues.Create(CodeAlphabet);

    // RFC 3986 unreserved characters and sub-delims, plus ':' and '/'. Everything else (spaces, quotes, '<', '>', '{', '}',
    // '|', '^', '`', and the '@', '?', '#', '%', '\' that would change what the address means) is refused, because Uri would
    // escape it silently and the link would then no longer parse.
    private static readonly SearchValues<char> _addressCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~!$&'()*+,;=:/");

    private SetupLink(string address, Guid serverId, string publicKey, string code)
    {
        Address = address;
        ServerId = serverId;
        PublicKey = publicKey;
        Code = code;
    }

    /// <summary>Gets the server's address, such as <c>https://media.example.org</c>, without a trailing slash.</summary>
    public string Address { get; }

    /// <summary>Gets the server's permanent ID.</summary>
    public Guid ServerId { get; }

    /// <summary>Gets the server's Ed25519 public key: 32 bytes as unpadded base64url.</summary>
    public string PublicKey { get; }

    /// <summary>Gets the setup code: <see cref="CodeLength"/> characters of <see cref="CodeAlphabet"/>, without dashes.</summary>
    /// <remarks>
    /// The code is the secret of the link. It is left out of JSON (<see cref="JsonIgnoreAttribute"/>) and of
    /// <see cref="ToString"/>, but a structured logger that destructures the object (<c>{@Link}</c>) reads public
    /// properties directly: never pass a <see cref="SetupLink"/> to a log as an object, only <see cref="ToString"/>.
    /// </remarks>
    [JsonIgnore]
    public string Code { get; }

    /// <summary>Makes a link from the server's facts.</summary>
    /// <param name="address">The address a phone reaches the server at; see <see cref="TryNormalizeAddress"/>.</param>
    /// <param name="serverId">The server's ID.</param>
    /// <param name="publicKey">The server's public key, 32 bytes as unpadded base64url.</param>
    /// <param name="code">The setup code, without dashes.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentException">Thrown when one of the values would not make a valid link.</exception>
    public static SetupLink Create(string address, Guid serverId, string publicKey, string code)
    {
        if (!TryNormalizeAddress(address, out var normalized))
        {
            throw new ArgumentException("Not an http or https address without user name, query, or fragment.", nameof(address));
        }

        if (serverId == Guid.Empty)
        {
            throw new ArgumentException("A server ID is needed.", nameof(serverId));
        }

        if (!IsPublicKey(publicKey))
        {
            throw new ArgumentException("Not 32 bytes as unpadded base64url.", nameof(publicKey));
        }

        if (!IsCode(code))
        {
            throw new ArgumentException("Not a setup code.", nameof(code));
        }

        return new SetupLink(normalized, serverId, publicKey, code);
    }

    /// <summary>Reads a scanned link.</summary>
    /// <param name="text">The text of the QR code.</param>
    /// <param name="link">The link, or <c>null</c> when the text is not one.</param>
    /// <returns><c>true</c> when <paramref name="text"/> is a setup link of this version.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out SetupLink? link) => TryParse(text, out link, out _);

    /// <summary>Reads a scanned link and says why it was refused.</summary>
    /// <param name="text">The text of the QR code.</param>
    /// <param name="link">The link, or <c>null</c> when the text is not one.</param>
    /// <param name="error">Why the text was refused, or <see cref="SetupLinkError.None"/>.</param>
    /// <returns><c>true</c> when <paramref name="text"/> is a setup link of this version.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out SetupLink? link, out SetupLinkError error)
    {
        link = null;
        error = Read(text, out var address, out var serverId, out var publicKey, out var code);
        if (error != SetupLinkError.None)
        {
            return false;
        }

        link = new SetupLink(address!, serverId, publicKey!, code!);
        return true;
    }

    /// <summary>
    /// Checks a server address and brings it into the form a link carries: an absolute <c>http</c> or <c>https</c>
    /// address of printable ASCII, at most <see cref="MaxAddressLength"/> characters, with a host and an optional path,
    /// but without user name, password, query, fragment, percent escapes, backslashes, or dot segments.
    /// </summary>
    /// <param name="address">The address, such as <c>https://media.example.org/</c> or <c>http://192.168.1.20:8790</c>.</param>
    /// <param name="normalized">The address without a trailing slash, with the host in lower case and without a default port.</param>
    /// <returns><c>true</c> when the address can go into a link.</returns>
    public static bool TryNormalizeAddress(string? address, [NotNullWhen(true)] out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrEmpty(address) || address.Length > MaxAddressLength || !HasAddressCharactersOnly(address)
            || !Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || address.IndexOf("://", StringComparison.Ordinal) != uri.Scheme.Length
            || uri.Host.Length == 0
            || uri.UserInfo.Length != 0)
        {
            return false;
        }

        // Dot segments would let the address point somewhere other than it reads; Uri removes them silently, so look at the text.
        var path = address.AsSpan(uri.Scheme.Length + 3);
        var slash = path.IndexOf('/');
        path = slash < 0 ? [] : path[slash..];
        foreach (var segment in path.ToString().Split('/'))
        {
            if (segment is "." or "..")
            {
                return false;
            }
        }

        normalized = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return normalized.Length <= MaxAddressLength;
    }

    /// <summary>Writes the whole link, setup code included. Show it as a QR code; never write it to a log or a URL query.</summary>
    /// <returns>The link, such as <c>https://media.example.org/setup#v=1&amp;server=…&amp;key=…&amp;code=…</c>.</returns>
    public string Format() =>
        string.Create(CultureInfo.InvariantCulture, $"{Address}{Path}#{VersionField}={Version}&{ServerField}={ServerId:D}&{KeyField}={PublicKey}&{CodeField}={Code}");

    /// <summary>Describes the link without its setup code.</summary>
    /// <returns>The address and the server ID.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"SetupLink {{ Address = {Address}, ServerId = {ServerId:D} }}");

    private static SetupLinkError Read(string? text, out string? address, out Guid serverId, out string? publicKey, out string? code)
    {
        address = null;
        serverId = Guid.Empty;
        publicKey = null;
        code = null;
        if (string.IsNullOrEmpty(text))
        {
            return SetupLinkError.Empty;
        }

        if (text.Length > MaxLength)
        {
            return SetupLinkError.TooLong;
        }

        if (!IsPrintableAscii(text))
        {
            return SetupLinkError.InvalidCharacters;
        }

        var hash = text.IndexOf('#', StringComparison.Ordinal);
        if (hash < 0 || !text.AsSpan(0, hash).EndsWith(Path, StringComparison.Ordinal))
        {
            return SetupLinkError.NotASetupLink;
        }

        // The address must already be in its normal form, so that what a person reads is what the app opens.
        var written = text[..(hash - Path.Length)];
        if (!TryNormalizeAddress(written, out var normalized) || !string.Equals(normalized, written, StringComparison.Ordinal))
        {
            return SetupLinkError.InvalidAddress;
        }

        if (!TryReadFields(text.AsSpan(hash + 1), out var version, out var server, out var key, out var setupCode))
        {
            return version is not null && version != Version.ToString(CultureInfo.InvariantCulture)
                ? SetupLinkError.UnsupportedVersion
                : SetupLinkError.Malformed;
        }

        if (version != Version.ToString(CultureInfo.InvariantCulture))
        {
            return SetupLinkError.UnsupportedVersion;
        }

        if (!Guid.TryParseExact(server, "D", out var id) || id == Guid.Empty)
        {
            return SetupLinkError.InvalidServerId;
        }

        if (!IsPublicKey(key))
        {
            return SetupLinkError.InvalidPublicKey;
        }

        if (!IsCode(setupCode))
        {
            return SetupLinkError.InvalidCode;
        }

        address = normalized;
        serverId = id;
        publicKey = key;
        code = setupCode;
        return SetupLinkError.None;
    }

    private static bool TryReadFields(ReadOnlySpan<char> fragment, out string? version, out string? server, out string? key, out string? code)
    {
        version = server = key = code = null;
        var complete = true;
        foreach (var range in fragment.Split('&'))
        {
            var pair = fragment[range];
            var equals = pair.IndexOf('=');
            var name = equals > 0 ? pair[..equals].ToString() : string.Empty;
            var value = pair[(equals + 1)..].ToString();
            switch (name)
            {
                case VersionField when version is null:
                    version = value;
                    break;
                case ServerField when server is null:
                    server = value;
                    break;
                case KeyField when key is null:
                    key = value;
                    break;
                case CodeField when code is null:
                    code = value;
                    break;
                default:
                    // A field this version does not have, a field given twice, or a piece without a name.
                    complete = false;
                    break;
            }
        }

        return complete && version is not null && server is not null && key is not null && code is not null;
    }

    private static bool IsPublicKey([NotNullWhen(true)] string? key)
    {
        // TryDecodeFromChars throws on a character outside the alphabet, so the text is checked first.
        if (key is null || key.Length != PublicKeyLength || !Base64Url.IsValid(key, out var decodedLength) || decodedLength != PublicKeyBytes)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[PublicKeyBytes + 2];
        if (!Base64Url.TryDecodeFromChars(key, bytes, out var written) || written != PublicKeyBytes)
        {
            return false;
        }

        // Only the canonical spelling: the unused low bits of the last character must be zero.
        Span<char> again = stackalloc char[PublicKeyLength];
        return Base64Url.TryEncodeToChars(bytes[..PublicKeyBytes], again, out var length)
            && length == PublicKeyLength
            && again.SequenceEqual(key);
    }

    private static bool IsCode([NotNullWhen(true)] string? code) =>
        code is { Length: CodeLength } && code.AsSpan().IndexOfAnyExcept(_codeCharacters) < 0;

    // The brackets of an IPv6 host ("http://[fd00::20]:8790") are allowed in the authority only; Uri checks their content.
    private static bool HasAddressCharactersOnly(string address)
    {
        var text = address.AsSpan();
        var authorityStart = text.IndexOf("://", StringComparison.Ordinal);
        if (authorityStart < 0)
        {
            return text.IndexOfAnyExcept(_addressCharacters) < 0;
        }

        authorityStart += 3;
        var pathStart = text[authorityStart..].IndexOf('/');
        var authorityEnd = pathStart < 0 ? text.Length : authorityStart + pathStart;
        foreach (var character in text[authorityStart..authorityEnd])
        {
            if (!_addressCharacters.Contains(character) && character is not ('[' or ']'))
            {
                return false;
            }
        }

        return text[..authorityStart].IndexOfAnyExcept(_addressCharacters) < 0
            && text[authorityEnd..].IndexOfAnyExcept(_addressCharacters) < 0;
    }

    private static bool IsPrintableAscii(string text) => text.AsSpan().IndexOfAnyExceptInRange('!', '~') < 0;
}
