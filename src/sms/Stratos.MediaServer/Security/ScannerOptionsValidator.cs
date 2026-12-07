// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;

namespace Stratos.MediaServer.Security;

/// <summary>Checks the <c>Stratos:Security:Scanners</c> section at start-up.</summary>
internal sealed class ScannerOptionsValidator : IValidateOptions<ScannerOptions>
{
    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, ScannerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();
        if (options.TarpitSeconds is < 0 or > 60)
        {
            errors.Add($"{ScannerOptions.SectionName}:TarpitSeconds must be between 0 and 60.");
        }

        if (options.MaxTarpitted is < 1 or > 1000)
        {
            errors.Add($"{ScannerOptions.SectionName}:MaxTarpitted must be between 1 and 1000.");
        }

        if (options.BlockDays is < 0 or > ScannerSettings.MaxBlockDays)
        {
            errors.Add($"{ScannerOptions.SectionName}:BlockDays must be between 0 and 9999 (0 = until removed).");
        }

        if (options.SignInBlockMinutes is < 0 or > 1440)
        {
            errors.Add($"{ScannerOptions.SectionName}:SignInBlockMinutes must be between 0 and 1440.");
        }

        if (options.ProbePaths.Any(path => string.IsNullOrWhiteSpace(path.Trim().Trim('/'))))
        {
            errors.Add($"{ScannerOptions.SectionName}:ProbePaths must not hold an empty path (that would trap every request).");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
