// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Server;

/// <summary>Why <see cref="SetupLink.TryParse(string?, out SetupLink?, out SetupLinkError)"/> refused a text.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<SetupLinkError>))]
public enum SetupLinkError
{
    /// <summary>The text is a setup link.</summary>
    None,

    /// <summary>There is no text.</summary>
    Empty,

    /// <summary>The text is longer than <see cref="SetupLink.MaxLength"/>.</summary>
    TooLong,

    /// <summary>The text has characters a setup link never has (spaces, control or non-ASCII characters).</summary>
    InvalidCharacters,

    /// <summary>The text is not of the form <c>&lt;address&gt;/setup#&lt;fields&gt;</c>.</summary>
    NotASetupLink,

    /// <summary>The address is not an <c>http</c> or <c>https</c> address without user name, query, or fragment.</summary>
    InvalidAddress,

    /// <summary>The link names a version this code does not know; it is never guessed.</summary>
    UnsupportedVersion,

    /// <summary>The fragment is not exactly the fields of this version, each once.</summary>
    Malformed,

    /// <summary>The server ID is not a UUID in its usual form, or it is empty.</summary>
    InvalidServerId,

    /// <summary>The public key is not 32 bytes as unpadded base64url.</summary>
    InvalidPublicKey,

    /// <summary>The setup code is not <see cref="SetupLink.CodeLength"/> characters of <see cref="SetupLink.CodeAlphabet"/>.</summary>
    InvalidCode,
}
