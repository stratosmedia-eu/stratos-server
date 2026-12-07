// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.MediaServer.Backup;

/// <summary>The errors of backup and restore. Codes start with <c>backup.</c>.</summary>
internal static class BackupErrors
{
    /// <summary>Gets the error for a passphrase that is empty or too short.</summary>
    public static Error PassphraseWeak { get; } = Error.Validation(
        "backup.passphraseWeak",
        $"The passphrase needs at least {BackupArchive.MinPassphraseLength} characters.");

    /// <summary>Gets the error for a file that is not a Stratos backup, or whose format this server does not know.</summary>
    public static Error NotABackup { get; } = Error.Validation(
        "backup.notABackup",
        "This file is not a Stratos backup, or it was made by a newer version.");

    /// <summary>Gets the error for a wrong passphrase or a damaged or cut-off file; the two cannot be told apart.</summary>
    public static Error WrongPassphraseOrDamaged { get; } = Error.Validation(
        "backup.wrongPassphraseOrDamaged",
        "The passphrase is wrong, or the backup file is damaged. A lost passphrase cannot be recovered.");

    /// <summary>Gets the error for a database provider the backup does not cover yet.</summary>
    public static Error ProviderNotSupported { get; } = Error.Validation(
        "backup.providerNotSupported",
        "Backup and restore of this database provider is not available yet; only the SQLite database is covered.");

    /// <summary>Gets the error for a restore onto a server that already has data.</summary>
    public static Error TargetNotEmpty { get; } = Error.Conflict(
        "backup.targetNotEmpty",
        "This data directory already holds a server (identity or database). Restore onto a fresh install, or empty the directory first.");

    /// <summary>Gets the error for a backup whose content is not what a Stratos backup holds (a missing manifest or an unsafe path).</summary>
    public static Error Malformed { get; } = Error.Validation(
        "backup.malformed",
        "The backup opens, but its content is not a valid Stratos backup.");
}
