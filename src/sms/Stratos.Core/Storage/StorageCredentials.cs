// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Storage;

/// <summary>
/// The user name and password the server uses to read a root on a network share (GLOSSARY: storage
/// credentials; DECISIONS.md D-11). A root without credentials is read as guest.
/// </summary>
/// <remarks>
/// They are a secret: stored encrypted, never returned by the API, never logged. <see cref="ToString"/>
/// shows nothing of them, so a credential that ends up in a log message or an exception text by accident
/// stays hidden.
/// </remarks>
public sealed record StorageCredentials
{
    /// <summary>The largest number of characters in a user name, a password, or a domain.</summary>
    public const int MaxLength = 256;

    /// <summary>Creates credentials.</summary>
    /// <param name="userName">The user name on the share's server. Not empty.</param>
    /// <param name="password">The password. May be empty; it is never trimmed.</param>
    /// <param name="domain">The domain or workgroup of the user, when the server needs one.</param>
    /// <exception cref="ArgumentException">Thrown when the user name is empty or a value is longer than <see cref="MaxLength"/>.</exception>
    public StorageCredentials(string userName, string password, string? domain = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentNullException.ThrowIfNull(password);
        if (userName.Length > MaxLength || password.Length > MaxLength || domain?.Length > MaxLength)
        {
            throw new ArgumentException($"A user name, password, or domain has at most {MaxLength} characters.", nameof(userName));
        }

        UserName = userName;
        Password = password;
        Domain = string.IsNullOrWhiteSpace(domain) ? null : domain;
    }

    /// <summary>Gets the user name on the share's server.</summary>
    public string UserName { get; }

    /// <summary>Gets the password.</summary>
    public string Password { get; }

    /// <summary>Gets the domain or workgroup of the user, or <c>null</c> when none is needed.</summary>
    public string? Domain { get; }

    /// <summary>Returns a text without the user name, the password, or the domain.</summary>
    /// <returns>A fixed text.</returns>
    public override string ToString() => "StorageCredentials { *** }";
}
