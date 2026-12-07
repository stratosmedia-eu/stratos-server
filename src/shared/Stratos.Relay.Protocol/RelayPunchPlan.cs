// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>What a client knows after the offer: the server's candidates and when to start punching.</summary>
/// <param name="Answer">The server's answer with its candidates.</param>
/// <param name="Start">The relay's start signal with the delay.</param>
public sealed record RelayPunchPlan(SignalAnswer Answer, PunchStart Start);
