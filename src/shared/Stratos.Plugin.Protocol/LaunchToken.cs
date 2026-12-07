// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace Stratos.Plugin.Protocol;

/// <summary>
/// The secret of one worker launch. The host makes a new one for every start, writes it to the worker's standard input
/// (one line, then closes it: never on the command line or in the environment, where other processes can read it), and
/// sends it on every call. The worker accepts calls with this token only.
/// </summary>
public static class LaunchToken
{
    /// <summary>The number of random bytes in a token.</summary>
    public const int ByteLength = 32;

    /// <summary>The length of a token as text: base64url without padding.</summary>
    public const int TextLength = 43;

    /// <summary>Makes a new token from the operating system's random number generator.</summary>
    /// <returns>The token as base64url text.</returns>
    public static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteLength));

    /// <summary>Checks the form of a token: 43 base64url characters.</summary>
    /// <param name="token">The text to check.</param>
    /// <returns><c>true</c> when the text has the form of a token.</returns>
    public static bool IsWellFormed([NotNullWhen(true)] string? token) =>
        token is { Length: TextLength } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>Writes the metadata value that carries a token.</summary>
    /// <param name="token">The token.</param>
    /// <returns><c>Bearer &lt;token&gt;</c>.</returns>
    public static string ToAuthorization(string token) => WorkerProtocol.BearerPrefix + token;

    /// <summary>Checks the metadata value of a call against the launch's token, in constant time.</summary>
    /// <param name="authorization">The value of <see cref="WorkerProtocol.AuthorizationKey"/>, or <c>null</c> when absent.</param>
    /// <param name="expected">The launch's token.</param>
    /// <returns><c>true</c> when the call carries exactly that token.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="expected"/> is not a well-formed token.</exception>
    public static bool Matches(string? authorization, string expected)
    {
        if (!IsWellFormed(expected))
        {
            throw new ArgumentException("The expected token is not a well-formed launch token.", nameof(expected));
        }

        if (authorization is null || !authorization.StartsWith(WorkerProtocol.BearerPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var presented = Encoding.UTF8.GetBytes(authorization[WorkerProtocol.BearerPrefix.Length..]);
        return presented.Length == TextLength && CryptographicOperations.FixedTimeEquals(presented, Encoding.UTF8.GetBytes(expected));
    }
}
