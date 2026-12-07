// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SMBLibrary.Authentication.GSSAPI;
using SMBLibrary.Authentication.NTLM;
using SMBLibrary.Client;
using SMBLibrary.Client.Authentication;

namespace Stratos.Storage.Smb;

/// <summary>
/// The anonymous NTLM logon, which is how a share with guest access is reached without any user name.
/// </summary>
/// <remarks>
/// SMBLibrary's own anonymous logon adds an integrity code made with a random session key. Samba then
/// either refuses the logon or accepts it and refuses the next signed request (spike NSRC-01). This client
/// sends the anonymous message as the protocol defines it (MS-NLMP 3.1.5.1.2): no user, no response, no
/// integrity code, and a session key of sixteen zero bytes.
/// </remarks>
internal sealed class AnonymousAuthenticationClient()
    : NTLMAuthenticationClient(string.Empty, string.Empty, string.Empty, null, AuthenticationMethod.NTLMv2)
{
    private static readonly byte[] _sessionKey = new byte[16];

    /// <inheritdoc/>
    public override byte[] GetSessionKey() => _sessionKey;

    /// <inheritdoc/>
    protected override byte[] GetAuthenticateMessage(byte[] securityBlob)
    {
        var message = new AuthenticateMessage
        {
            NegotiateFlags = NegotiateFlags.Anonymous
                | NegotiateFlags.UnicodeEncoding
                | NegotiateFlags.NTLMSessionSecurity
                | NegotiateFlags.ExtendedSessionSecurity
                | NegotiateFlags.Version
                | NegotiateFlags.Use128BitEncryption
                | NegotiateFlags.Use56BitEncryption,
            UserName = string.Empty,
            DomainName = string.Empty,
            WorkStation = string.Empty,
            LmChallengeResponse = new byte[1],
            NtChallengeResponse = [],
            EncryptedRandomSessionKey = [],
            Version = NTLMVersion.Server2003,
        };

        // The server's challenge arrives wrapped in SPNEGO whenever the negotiation was; the answer goes back the same way.
        return IsSpnego(securityBlob)
            ? new SimpleProtectedNegotiationTokenResponse { ResponseToken = message.GetBytes() }.GetBytes()
            : message.GetBytes();
    }

    private static bool IsSpnego(byte[] securityBlob)
    {
        try
        {
            return SimpleProtectedNegotiationToken.ReadToken(securityBlob, 0, false) is SimpleProtectedNegotiationTokenResponse;
        }
        catch (Exception exception) when (exception is ArgumentException or IndexOutOfRangeException or InvalidDataException or FormatException)
        {
            // Not a SPNEGO token: a bare NTLM challenge.
            return false;
        }
    }
}
