// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>Why a message was refused.</summary>
/// <param name="Code">One of the <see cref="RelayErrorCodes"/>.</param>
/// <param name="Message">A short English sentence for logs. It never repeats the refused message.</param>
public sealed record RelayError(string Code, string Message);
