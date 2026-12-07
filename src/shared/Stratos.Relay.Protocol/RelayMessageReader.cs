// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Stratos.Relay.Protocol;

/// <summary>
/// Reads one received message as the type the connection expects next. The envelope check of
/// <see cref="RelayMessageParser"/> runs first (size, JSON, version, type); any other type is
/// <see cref="RelayErrorCodes.UnexpectedMessage"/>.
/// </summary>
public static class RelayMessageReader
{
    /// <summary>Reads a <see cref="RelayHello"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="hello">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadHello(ReadOnlySpan<byte> message, [NotNullWhen(true)] out RelayHello? hello, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.RelayHello, RelayJsonContext.Default.RelayHello, out hello, out error, static m => ValidatePowBits(m.PowBits));

    /// <summary>Reads a <see cref="ServerRegister"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="register">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadRegister(ReadOnlySpan<byte> message, [NotNullWhen(true)] out ServerRegister? register, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.ServerRegister, RelayJsonContext.Default.ServerRegister, out register, out error);

    /// <summary>Reads a <see cref="RelayWelcome"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="welcome">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadWelcome(ReadOnlySpan<byte> message, [NotNullWhen(true)] out RelayWelcome? welcome, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.RelayWelcome, RelayJsonContext.Default.RelayWelcome, out welcome, out error);

    /// <summary>Reads a <see cref="ServerClients"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="clients">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadClients(ReadOnlySpan<byte> message, [NotNullWhen(true)] out ServerClients? clients, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.ServerClients, RelayJsonContext.Default.ServerClients, out clients, out error);

    /// <summary>Reads a <see cref="RelayErrorMessage"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="refusal">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadError(ReadOnlySpan<byte> message, [NotNullWhen(true)] out RelayErrorMessage? refusal, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.Error, RelayJsonContext.Default.RelayErrorMessage, out refusal, out error);

    /// <summary>Reads a <see cref="ClientConnect"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="request">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadConnect(ReadOnlySpan<byte> message, [NotNullWhen(true)] out ClientConnect? request, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.ClientConnect, RelayJsonContext.Default.ClientConnect, out request, out error);

    /// <summary>Reads a <see cref="RelayConnected"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="connected">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadConnected(ReadOnlySpan<byte> message, [NotNullWhen(true)] out RelayConnected? connected, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.RelayConnected, RelayJsonContext.Default.RelayConnected, out connected, out error, static m => ValidateSession(m.Session));

    /// <summary>Reads a <see cref="SessionOpen"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="open">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadSessionOpen(ReadOnlySpan<byte> message, [NotNullWhen(true)] out SessionOpen? open, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.SessionOpen, RelayJsonContext.Default.SessionOpen, out open, out error, static m => ValidateSession(m.Session) ?? (RelayEncoding.TryDecodeExact(m.ClientKey, RelayRegistrationTranscript.PublicKeyBytes, out _) ? null : Invalid));

    /// <summary>Reads a <see cref="SignalOffer"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="offer">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadOffer(ReadOnlySpan<byte> message, [NotNullWhen(true)] out SignalOffer? offer, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.SignalOffer, RelayJsonContext.Default.SignalOffer, out offer, out error, static m => ValidateSession(m.Session) ?? ValidateCandidates(m.Candidates, minimum: 0));

    /// <summary>Reads a <see cref="SignalAnswer"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="answer">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadAnswer(ReadOnlySpan<byte> message, [NotNullWhen(true)] out SignalAnswer? answer, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.SignalAnswer, RelayJsonContext.Default.SignalAnswer, out answer, out error, static m => ValidateSession(m.Session) ?? ValidateCandidates(m.Candidates, minimum: 0));

    /// <summary>Reads a <see cref="SignalCandidates"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="candidates">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadCandidates(ReadOnlySpan<byte> message, [NotNullWhen(true)] out SignalCandidates? candidates, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.SignalCandidates, RelayJsonContext.Default.SignalCandidates, out candidates, out error, static m => ValidateSession(m.Session) ?? ValidateCandidates(m.Candidates, minimum: 1));

    /// <summary>Reads a <see cref="PunchStart"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="start">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadPunchStart(ReadOnlySpan<byte> message, [NotNullWhen(true)] out PunchStart? start, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.PunchStart, RelayJsonContext.Default.PunchStart, out start, out error, static m => ValidateSession(m.Session) ?? (m.DelayMs is >= 0 and <= RelayProtocol.MaxPunchDelayMs ? null : Invalid));

    /// <summary>Reads a <see cref="SessionClose"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="close">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadSessionClose(ReadOnlySpan<byte> message, [NotNullWhen(true)] out SessionClose? close, [NotNullWhen(false)] out RelayError? error) =>
        TryRead(message, RelayMessageTypes.SessionClose, RelayJsonContext.Default.SessionClose, out close, out error, static m => ValidateSession(m.Session) ?? (SessionCloseReasons.IsKnown(m.Reason) ? null : Invalid));

    private static readonly RelayError Invalid = new(RelayErrorCodes.Malformed, "The message is not a valid relay message.");

    private static RelayError? ValidatePowBits(int bits) => bits switch
    {
        < 0 => Invalid,
        > RelayProtocol.MaxPowBits => new(RelayErrorCodes.LimitExceeded, "The hello asks for more proof of work than the protocol allows."),
        _ => null,
    };

    private static RelayError? ValidateSession(string? session) => RelaySessionIds.IsValid(session) ? null : Invalid;

    private static RelayError? ValidateCandidates(IReadOnlyList<RelayCandidate>? candidates, int minimum)
    {
        if (candidates is null || candidates.Count < minimum)
        {
            return Invalid;
        }

        if (candidates.Count > RelayProtocol.MaxCandidatesPerMessage)
        {
            return new(RelayErrorCodes.LimitExceeded, "The message carries more candidates than the protocol allows.");
        }

        return candidates.All(candidate => candidate is not null && candidate.TryGetEndPoint(out _)) ? null : Invalid;
    }

    internal static bool TryRead<T>(
        ReadOnlySpan<byte> message,
        string expectedType,
        JsonTypeInfo<T> typeInfo,
        [NotNullWhen(true)] out T? value,
        [NotNullWhen(false)] out RelayError? error,
        Func<T, RelayError?>? validate = null)
        where T : class
    {
        value = null;
        if (!RelayMessageParser.TryParse(message, out var envelope, out error))
        {
            return false;
        }

        if (!string.Equals(envelope.Type, expectedType, StringComparison.Ordinal))
        {
            error = new(RelayErrorCodes.UnexpectedMessage, "The message type is not expected now.");
            return false;
        }

        try
        {
            value = JsonSerializer.Deserialize(message, typeInfo);
        }
        catch (JsonException)
        {
            value = null;
        }

        if (value is null)
        {
            error = Invalid;
            return false;
        }

        // The fields' forms (session IDs, keys, candidates, limits): a message that names a session or a candidate in any
        // other spelling is refused whole.
        error = validate?.Invoke(value);
        if (error is not null)
        {
            value = null;
            return false;
        }

        return true;
    }
}
