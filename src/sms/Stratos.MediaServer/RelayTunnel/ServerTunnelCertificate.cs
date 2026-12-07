// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Stratos.MediaServer.Identity;
using Stratos.Relay.Protocol.Tunnel;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// The server's tunnel certificate (<c>TUNNEL.md</c> 4.2): a P-256 certificate endorsed by the server's identity key, valid
/// for 48 hours and replaced every 24, made at first use. Its private key stays in memory (on Windows SChannel needs it
/// imported into the key store; the PoC targets Linux servers).
/// </summary>
/// <param name="identity">The server's identity key, which endorses the certificate.</param>
/// <param name="time">The clock.</param>
internal sealed class ServerTunnelCertificate(IServerIdentity identity, TimeProvider time) : IDisposable
{
    private static readonly TimeSpan _renewAfter = TimeSpan.FromHours(24);
    private static readonly TimeSpan _backdate = TimeSpan.FromMinutes(1);
    private readonly Lock _lock = new();
    private X509Certificate2? _certificate;
    private X509Certificate2? _previous;
    private SslStreamCertificateContext? _context;
    private DateTimeOffset _madeAt;

    /// <summary>Gets the certificate context for the next handshake, making a new certificate when the current one is a day old.</summary>
    /// <returns>The context with the endorsed certificate.</returns>
    public SslStreamCertificateContext GetCurrent()
    {
        var now = time.GetUtcNow();
        lock (_lock)
        {
            if (_context is not null && now - _madeAt < _renewAfter)
            {
                return _context;
            }

            var notBefore = now - _backdate;
            var made = TunnelCertificate.Create(
                TunnelCertificateRole.Server,
                identity.IdentityKey.PublicKey.Export(NSec.Cryptography.KeyBlobFormat.RawPublicKey),
                transcript => identity.Sign(transcript),
                identity.Id,
                notBefore,
                notBefore + TunnelCertificate.MaxOwnValidity);
            var usable = OperatingSystem.IsWindows() ? ReimportForSchannel(made) : made;

            // The old certificate may still serve handshakes in flight, so it is kept for one more renewal (a day) and
            // disposed then: on Windows its private key sits in the user's key store until it is (SEC-AUDIT-POC L2).
            _previous?.Dispose();
            _previous = _certificate;
            _certificate = usable;
            _context = SslStreamCertificateContext.Create(usable, additionalCertificates: null, offline: true);
            _madeAt = now;
            return _context;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_lock)
        {
            _certificate?.Dispose();
            _previous?.Dispose();
            _certificate = null;
            _previous = null;
            _context = null;
        }
    }

    private static X509Certificate2 ReimportForSchannel(X509Certificate2 made)
    {
        using (made)
        {
            return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), password: null);
        }
    }
}
