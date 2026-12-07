// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Stratos.Core.Results;

/// <summary>
/// An expected failure of a domain or application operation: what went wrong, for code and for people.
/// </summary>
/// <remarks>
/// <para>
/// Errors are values, not exceptions (DECISIONS.md D-09). A method that can fail in an expected way
/// returns a <see cref="Result"/> or <see cref="Result{T}"/> that carries one.
/// </para>
/// <para>
/// Errors are declared in per-area catalogs (<c>LibraryErrors</c>, <c>AuthErrors</c>, …) so that each
/// code has exactly one definition. Two errors are equal when code, message, and kind are equal.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "'Error' is only a keyword in Visual Basic, which no Stratos code uses; the name is the one the plan and the rules use.")]
public sealed record Error
{
    /// <summary>Creates an error.</summary>
    /// <param name="code">
    /// The stable, machine-readable key: camelCase segments separated by dots, the area first
    /// (<c>library.notFound</c>). Clients and tests match on it, so it never changes once released.
    /// </param>
    /// <param name="message">
    /// The explanation for a person. It may end up in an API response, so it never contains secrets.
    /// </param>
    /// <param name="kind">The category of the failure.</param>
    /// <param name="extensions">
    /// Further machine-readable facts about this failure (a count, for example), which the API adds to the
    /// Problem Details body. Not part of equality. <c>null</c> when there are none.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="code"/> or <paramref name="message"/> is empty or white space.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="kind"/> is not a defined value.</exception>
    public Error(string code, string message, ErrorKind kind, IReadOnlyDictionary<string, object>? extensions = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown error kind.");
        }

        Code = code;
        Message = message;
        Kind = kind;
        Extensions = extensions;
    }

    /// <summary>Gets the stable, machine-readable key of the error (<c>library.notFound</c>).</summary>
    public string Code { get; }

    /// <summary>Gets the explanation for a person.</summary>
    public string Message { get; }

    /// <summary>Gets the category of the failure.</summary>
    public ErrorKind Kind { get; }

    /// <summary>
    /// Gets further machine-readable facts about this failure, or <c>null</c>. They are not part of equality: the
    /// message already says what they say.
    /// </summary>
    public IReadOnlyDictionary<string, object>? Extensions { get; }

    /// <summary>Creates a <see cref="ErrorKind.Validation"/> error.</summary>
    /// <param name="code">The stable key of the error.</param>
    /// <param name="message">The explanation for a person.</param>
    /// <returns>The error.</returns>
    public static Error Validation(string code, string message) => new(code, message, ErrorKind.Validation);

    /// <summary>Creates a <see cref="ErrorKind.NotFound"/> error.</summary>
    /// <param name="code">The stable key of the error.</param>
    /// <param name="message">The explanation for a person.</param>
    /// <returns>The error.</returns>
    public static Error NotFound(string code, string message) => new(code, message, ErrorKind.NotFound);

    /// <summary>Creates a <see cref="ErrorKind.Conflict"/> error.</summary>
    /// <param name="code">The stable key of the error.</param>
    /// <param name="message">The explanation for a person.</param>
    /// <param name="extensions">Further machine-readable facts, or <c>null</c> (see <see cref="Extensions"/>).</param>
    /// <returns>The error.</returns>
    public static Error Conflict(string code, string message, IReadOnlyDictionary<string, object>? extensions = null) =>
        new(code, message, ErrorKind.Conflict, extensions);

    /// <summary>Creates a <see cref="ErrorKind.Forbidden"/> error.</summary>
    /// <param name="code">The stable key of the error.</param>
    /// <param name="message">The explanation for a person.</param>
    /// <returns>The error.</returns>
    public static Error Forbidden(string code, string message) => new(code, message, ErrorKind.Forbidden);

    /// <summary>Creates an <see cref="ErrorKind.Unauthorized"/> error.</summary>
    /// <param name="code">The stable key of the error.</param>
    /// <param name="message">The explanation for a person.</param>
    /// <returns>The error.</returns>
    public static Error Unauthorized(string code, string message) => new(code, message, ErrorKind.Unauthorized);

    /// <summary>Creates an <see cref="ErrorKind.Unprocessable"/> error.</summary>
    /// <param name="code">The stable key of the error.</param>
    /// <param name="message">The explanation for a person.</param>
    /// <returns>The error.</returns>
    public static Error Unprocessable(string code, string message) => new(code, message, ErrorKind.Unprocessable);

    /// <summary>Creates an error for a caller who tried too often and has to wait.</summary>
    /// <param name="code">The stable, machine-readable code.</param>
    /// <param name="message">The message for the caller.</param>
    /// <returns>A <see cref="ErrorKind.RateLimited"/> error.</returns>
    public static Error RateLimited(string code, string message) => new(code, message, ErrorKind.RateLimited);

    /// <summary>Creates an <see cref="ErrorKind.Unexpected"/> error.</summary>
    /// <param name="code">The stable key of the error.</param>
    /// <param name="message">The explanation for a person.</param>
    /// <returns>The error.</returns>
    public static Error Unexpected(string code, string message) => new(code, message, ErrorKind.Unexpected);

    /// <summary>Tells whether another error has the same code, message, and kind.</summary>
    /// <param name="other">The error to compare with.</param>
    /// <returns><c>true</c> when they are equal; <see cref="Extensions"/> are not compared.</returns>
    public bool Equals(Error? other) =>
        other is not null && Code == other.Code && Message == other.Message && Kind == other.Kind;

    /// <summary>Gets a hash code that matches <see cref="Equals(Error?)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(Code, Message, Kind);

    /// <summary>Returns the code and the message, for logs and debugging.</summary>
    /// <returns>A string in the form <c>code: message</c>.</returns>
    public override string ToString() => $"{Code}: {Message}";
}
