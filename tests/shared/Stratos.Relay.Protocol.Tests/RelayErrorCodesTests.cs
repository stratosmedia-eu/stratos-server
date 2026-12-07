// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests the mapping of a peer's error code to one this version knows (audit A7, L4).</summary>
public sealed class RelayErrorCodesTests
{
    /// <summary>Verifies that a known code is kept, and that an unknown, empty or missing one reads as unexpected_message.</summary>
    /// <param name="code">The code a peer sent.</param>
    /// <param name="expected">The code the caller sees.</param>
    [Theory]
    [InlineData(RelayErrorCodes.NotAvailable, RelayErrorCodes.NotAvailable)]
    [InlineData(RelayErrorCodes.LimitExceeded, RelayErrorCodes.LimitExceeded)]
    [InlineData("go to evil.example.org", RelayErrorCodes.UnexpectedMessage)]
    [InlineData("", RelayErrorCodes.UnexpectedMessage)]
    [InlineData(null, RelayErrorCodes.UnexpectedMessage)]
    public void Normalize_Code_MapsToKnownCode(string? code, string expected) =>
        RelayErrorCodes.Normalize(code).Should().Be(expected);
}
