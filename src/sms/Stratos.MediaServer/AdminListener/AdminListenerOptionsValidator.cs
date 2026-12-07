// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.AdminListener;

/// <summary>Rejects an <see cref="AdminListenerOptions"/> that would put the administration on the media port or on an internet address.</summary>
/// <param name="stratos">The server options, for the media port.</param>
internal sealed class AdminListenerOptionsValidator(IOptions<StratosOptions> stratos) : IValidateOptions<AdminListenerOptions>
{
    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, AdminListenerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        if (options.HttpPort is < 1 or > 65535)
        {
            failures.Add($"{AdminListenerOptions.SectionName}:HttpPort must be between 1 and 65535.");
        }
        else if (options.HttpPort == stratos.Value.HttpPort)
        {
            failures.Add($"{AdminListenerOptions.SectionName}:HttpPort must differ from {StratosOptions.SectionName}:HttpPort ({stratos.Value.HttpPort}): the administration has a port of its own.");
        }

        foreach (var entry in options.BindAddresses)
        {
            if (!AdminListenerAddresses.TryParseBindAddress(entry, options.TrustCgnatVpn, out _))
            {
                failures.Add($"{AdminListenerOptions.SectionName}:BindAddresses has '{entry}'; each entry must be one home-network address of this machine (192.168.1.20, 10.0.0.5, fd00::5, 127.0.0.1; a 100.64.0.0/10 address only with Stratos:Admin:TrustCgnatVpn), never a wildcard or an internet address.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
