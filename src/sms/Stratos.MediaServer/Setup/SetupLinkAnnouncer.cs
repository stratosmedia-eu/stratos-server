// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Network;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Setup;

/// <summary>
/// Writes the setup link of a new server to the log as a QR code (AUTH-08.2 and 08.3), under the line with the setup
/// code, so that a phone can scan it instead of someone typing the address and the code.
/// </summary>
/// <param name="identity">The server's ID and public key, which the link carries so that the app can check the server.</param>
/// <param name="options">Gives <c>Stratos:PublicUrl</c>.</param>
/// <param name="localUrls">The server's home-network addresses.</param>
/// <param name="logger">Receives the QR code, or the reason there is none.</param>
/// <remarks>
/// The QR code works exactly as long as the setup code in it (30 minutes, a new one at every start), and only a server
/// without an account announces it. It holds the setup code, so a photo of it is as good as the code until the setup
/// is done, the same as the log line above it.
/// </remarks>
internal sealed partial class SetupLinkAnnouncer(
    IServerIdentity identity,
    IOptions<StratosOptions> options,
    LocalUrls localUrls,
    ILogger<SetupLinkAnnouncer> logger)
{
    /// <summary>Writes the QR code of the setup link for a setup code, or a line that says why there is none.</summary>
    /// <param name="code">The setup code of this start, without dashes.</param>
    public void Announce(string code) => Announce(code, localUrls.GetAtStartup());

    /// <summary>Writes the QR code of the setup link with the given home-network addresses.</summary>
    /// <param name="code">The setup code of this start, without dashes.</param>
    /// <param name="localAddresses">The server's home-network addresses, the best first.</param>
    internal void Announce(string code, IReadOnlyList<string> localAddresses)
    {
        var address = ChooseAddress(options.Value.PublicUrl, localAddresses);
        if (address is null)
        {
            LogNoAddress(logger);
            return;
        }

        var link = SetupLink.Create(address, identity.Id, identity.PublicKey, code);
        LogQrCode(logger, Environment.NewLine + SetupQrCode.Render(link.Format()));
    }

    /// <summary>
    /// Picks the address the QR code points at: the configured public address (a container with its own network or a
    /// reverse proxy cannot see how phones reach it), else the first home-network address of the host.
    /// </summary>
    /// <param name="publicUrl">The <c>Stratos:PublicUrl</c> setting; empty for none.</param>
    /// <param name="localAddresses">The home-network addresses, IPv4 first, as discovery reports them.</param>
    /// <returns>The address, or <c>null</c> when there is none to show.</returns>
    internal static string? ChooseAddress(string publicUrl, IReadOnlyList<string> localAddresses) =>
        SetupLink.TryNormalizeAddress(publicUrl, out var configured)
            ? configured
            : localAddresses.FirstOrDefault(address => SetupLink.TryNormalizeAddress(address, out _));

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "Or scan this with a phone to set the server up; it holds the setup code and works as long as the code:{QrCode}")]
    private static partial void LogQrCode(ILogger logger, string qrCode);

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Warning,
        Message = "No QR code for the setup: this server knows no address a phone reaches it at. Set Stratos:PublicUrl to that address (for example behind a reverse proxy), or use the setup code above.")]
    private static partial void LogNoAddress(ILogger logger);
}
