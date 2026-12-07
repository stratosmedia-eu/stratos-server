// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The relay's side of the registration: one fresh <see cref="RelayRegistrationChallenge"/> per connection. Pure, so the
/// relay's endpoint and the tests use the same checks.
/// </summary>
public sealed class RelayRegistrationVerifier
{
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _lifetime;
    private readonly RelayAccessSecret? _accessSecret;

    /// <summary>Creates the verifier of one relay.</summary>
    /// <param name="relayId">This relay's ID (<see cref="RelayIds"/>).</param>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="challengeLifetime">How long a challenge stays valid; at most <see cref="RelayProtocol.MaxChallengeLifetimeMs"/>. <c>null</c> means the maximum.</param>
    /// <param name="accessSecret">
    /// The shared secret of a private relay (SMRS-04): every answer must then carry its proof, checked before anything else.
    /// <c>null</c> for a public relay.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when the relay ID or the lifetime is not valid.</exception>
    public RelayRegistrationVerifier(string relayId, TimeProvider timeProvider, TimeSpan? challengeLifetime = null, RelayAccessSecret? accessSecret = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (!RelayIds.IsValid(relayId))
        {
            throw new ArgumentException("The relay ID is not valid.", nameof(relayId));
        }

        var lifetime = challengeLifetime ?? TimeSpan.FromMilliseconds(RelayProtocol.MaxChallengeLifetimeMs);
        if (lifetime <= TimeSpan.Zero || lifetime.TotalMilliseconds > RelayProtocol.MaxChallengeLifetimeMs)
        {
            throw new ArgumentException("The challenge lifetime is outside the protocol's range.", nameof(challengeLifetime));
        }

        RelayId = relayId;
        _timeProvider = timeProvider;
        _lifetime = lifetime;
        _accessSecret = accessSecret;
    }

    /// <summary>Gets this relay's ID.</summary>
    public string RelayId { get; }

    /// <summary>Gets how long a challenge stays valid.</summary>
    public TimeSpan ChallengeLifetime => _lifetime;

    /// <summary>Gets whether this relay is private: answers must prove they know its shared secret.</summary>
    public bool IsPrivate => _accessSecret is not null;

    /// <summary>Starts the registration of one connection with a fresh random nonce.</summary>
    /// <param name="powBits">The proof-of-work difficulty to ask for, 0 (none) to <see cref="RelayProtocol.MaxPowBits"/> (SMRS-04).</param>
    /// <returns>The challenge; send its <see cref="RelayRegistrationChallenge.Hello"/>, then verify the answer with it.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the difficulty is outside the protocol's range.</exception>
    public RelayRegistrationChallenge Begin(int powBits = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(powBits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(powBits, RelayProtocol.MaxPowBits);
        return new(RelayId, RandomNumberGenerator.GetBytes(RelayProtocol.NonceBytes), _timeProvider, _lifetime, powBits, _accessSecret);
    }
}
