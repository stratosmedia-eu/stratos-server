// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Stratos.Core.Auth.SecondFactors;
using Stratos.Core.Ids;
using Stratos.Core.Results;

namespace Stratos.MediaServer.Identity.SecondFactors;

/// <summary>
/// Enrols and checks an account's authenticator app (2FA-01, D-34). The secret is stored encrypted with Data Protection,
/// shown once at enrolment (Base32, for the client to turn into a QR code), and never returned, logged or put in a URL
/// afterwards.
/// </summary>
/// <remarks>Endpoints, throttling and audit events come with the sign-in step (2FA-03) and the routes card.</remarks>
internal sealed class TotpService : ISecondFactorVerifier
{
    /// <summary>The Data Protection purpose of TOTP secrets.</summary>
    internal const string ProtectorPurpose = "Stratos.SecondFactor.Totp.v1";

    private readonly ISecondFactorStore _store;
    private readonly IDataProtector _protector;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _clock;

    /// <summary>Initializes the service.</summary>
    /// <param name="store">Stores the factors.</param>
    /// <param name="protection">Encrypts the secrets.</param>
    /// <param name="ids">Makes factor IDs.</param>
    /// <param name="clock">The server's clock.</param>
    public TotpService(ISecondFactorStore store, IDataProtectionProvider protection, IIdGenerator ids, TimeProvider clock)
    {
        _store = store;
        _protector = protection.CreateProtector(ProtectorPurpose);
        _ids = ids;
        _clock = clock;
    }

    /// <summary>Creates and stores a new authenticator secret for an account.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The secret in Base32, to show once; or <see cref="SecondFactorErrors.AlreadyEnrolled"/>.</returns>
    public async Task<Result<string>> EnrolAsync(Guid accountId, CancellationToken cancellationToken = default)
    {
        var secret = Totp.NewSecret();
        try
        {
            var factor = new TotpFactor(_ids.NewId(), accountId, _protector.Protect(secret), null, _clock.GetUtcNow());
            return await _store.AddTotpAsync(factor, cancellationToken).ConfigureAwait(false)
                ? Base32.Encode(secret)
                : SecondFactorErrors.AlreadyEnrolled;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    /// <inheritdoc/>
    public async Task<bool> HasFactorAsync(Guid accountId, CancellationToken cancellationToken = default) =>
        await _store.FindTotpAsync(accountId, cancellationToken).ConfigureAwait(false) is not null;

    /// <summary>Checks a code from the account's authenticator app and uses it up.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="code">The six digits the person typed.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the code is right, within ±30 s, and not used before; <c>false</c> otherwise or without an app.</returns>
    public async Task<bool> VerifyAsync(Guid accountId, string code, CancellationToken cancellationToken = default)
    {
        if (await _store.FindTotpAsync(accountId, cancellationToken).ConfigureAwait(false) is not { } factor)
        {
            return false;
        }

        byte[] secret;
        try
        {
            secret = _protector.Unprotect(factor.ProtectedSecret);
        }
        catch (CryptographicException)
        {
            // A secret this server cannot decrypt (lost key ring) never verifies; recovery codes or an admin reset help.
            return false;
        }

        try
        {
            var now = _clock.GetUtcNow();
            return Totp.Match(secret, code, now, factor.LastUsedStep) is { } step
                && await _store.TryUseStepAsync(factor.Id, step, now, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }
}
