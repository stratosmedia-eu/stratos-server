// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Configuration;

/// <summary>
/// Turns the configured <see cref="StratosOptions"/> into resolved ones (absolute directories) and rejects
/// an impossible port.
/// </summary>
internal sealed class StratosOptionsSetup : IPostConfigureOptions<StratosOptions>, IValidateOptions<StratosOptions>
{
    /// <inheritdoc/>
    public void PostConfigure(string? name, StratosOptions options)
    {
        options.DataDir = DataDirResolver.Resolve(options.DataDir);
        options.CacheDir = ResolveSubdirectory(options.CacheDir, options.DataDir, "cache");
        options.LogDir = ResolveSubdirectory(options.LogDir, options.DataDir, "logs");
        options.AdminAppDir = ResolveSubdirectory(options.AdminAppDir, AppContext.BaseDirectory, "admin");
        options.WebAppDir = ResolveSubdirectory(options.WebAppDir, AppContext.BaseDirectory, "web");
    }

    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, StratosOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.LogRetainDays is < 1 or > 365)
        {
            return ValidateOptionsResult.Fail($"Stratos:LogRetainDays is {options.LogRetainDays}; it must be between 1 and 365.");
        }

        if (options.LogMaxFileMegabytes is < 1 or > 100)
        {
            return ValidateOptionsResult.Fail($"Stratos:LogMaxFileMegabytes is {options.LogMaxFileMegabytes}; it must be between 1 and 100.");
        }

        if (options.HttpPort is < 1 or > 65535)
        {
            return ValidateOptionsResult.Fail($"Stratos:HttpPort is {options.HttpPort}; it must be between 1 and 65535.");
        }

        if (options.PublicUrl.Length > 0 && !SetupLink.TryNormalizeAddress(options.PublicUrl, out _))
        {
            return ValidateOptionsResult.Fail(
                "Stratos:PublicUrl must be an http or https address such as https://media.example.org, without user name, query, or fragment.");
        }

        // Test accounts have test passwords: they are only allowed where the relaxed test policy is on too.
        if (options.TestAccounts.Count > 0 && !options.RelaxedPasswordsForTesting)
        {
            return ValidateOptionsResult.Fail("Stratos:TestAccounts is set, but Stratos:RelaxedPasswordsForTesting is off. Test accounts are for a test server only.");
        }

        return options.TestAccounts.Any(account => string.IsNullOrWhiteSpace(account.Email) || string.IsNullOrEmpty(account.Password))
            ? ValidateOptionsResult.Fail("Every entry of Stratos:TestAccounts needs an Email and a Password.")
            : ValidateOptionsResult.Success;
    }

    private static string ResolveSubdirectory(string configured, string dataDir, string defaultName) =>
        string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(dataDir, defaultName)
            : Path.GetFullPath(configured.Trim());
}
