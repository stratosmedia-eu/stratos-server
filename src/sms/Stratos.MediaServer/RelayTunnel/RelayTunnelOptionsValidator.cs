// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Relay.Protocol;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>Checks <see cref="RelayTunnelOptions"/> at start, so a wrong relay setting stops the server instead of failing later.</summary>
internal sealed class RelayTunnelOptionsValidator : IValidateOptions<RelayTunnelOptions>
{
    /// <summary>The length of a 32-byte value in unpadded base64url.</summary>
    private const int Base64Url32Length = 43;

    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, RelayTunnelOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.IsConfigured)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        if (!Uri.TryCreate(options.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("wss" or "ws") || !string.IsNullOrEmpty(uri.UserInfo))
        {
            failures.Add("Stratos:Relay:Url must be a wss:// address (ws:// only with Stratos:Relay:AllowPlainWebSocket), without user name or password.");
        }
        else if (uri.Scheme == "ws" && !options.AllowPlainWebSocket)
        {
            failures.Add("Stratos:Relay:Url uses plain ws://; use wss://, or set Stratos:Relay:AllowPlainWebSocket for development.");
        }

        if (!RelayIds.IsValid(options.GetRelayId()))
        {
            failures.Add("The relay ID (Stratos:Relay:RelayId, or the host name of Stratos:Relay:Url) is not a valid host name.");
        }

        if (!string.IsNullOrEmpty(options.CertificatePin) && !RelayEncoding.TryDecodeExact(options.CertificatePin, 32, out _))
        {
            failures.Add("Stratos:Relay:CertificatePin must be the SHA-256 of the relay certificate's public key, unpadded base64url (43 characters).");
        }

        if (options.DeviceKeys.Length > RelayProtocol.MaxClientKeys
            || options.DeviceKeys.Any(key => key?.Length != Base64Url32Length || !RelayEncoding.TryDecodeExact(key, 32, out _)))
        {
            failures.Add($"Stratos:Relay:DeviceKeys must hold at most {RelayProtocol.MaxClientKeys} Ed25519 public keys, unpadded base64url.");
        }

        if (options.MaxTunnels is < 1 or > 1024 || options.MaxTunnelsPerDevice < 1 || options.MaxTunnelsPerDevice > options.MaxTunnels)
        {
            failures.Add("Stratos:Relay:MaxTunnels must be 1 to 1024, and MaxTunnelsPerDevice 1 to MaxTunnels.");
        }

        if (options.HandshakeTimeoutSeconds is < 1 or > 120)
        {
            failures.Add("Stratos:Relay:HandshakeTimeoutSeconds must be 1 to 120.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
