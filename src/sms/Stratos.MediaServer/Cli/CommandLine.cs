// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Audit;
using Stratos.Core.Database.Migrations;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Scanning;
using Stratos.Core.Database;
using Stratos.Database.Sqlite;
using Stratos.MediaServer.Backup;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Diagnostics;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Plugins;

namespace Stratos.MediaServer.Cli;

/// <summary>
/// The admin commands of the server binary (ADM-01): <c>identity show</c>, <c>urls</c>, <c>scan</c>, <c>plugins list</c>,
/// <c>admin reset-password</c>, <c>audit verify</c>, <c>audit checkpoint</c> (AUD-02), <c>import plex</c> (MIG-01.2). They run in a process of their own, next to a server that may be running, on the same data
/// directory and configuration, so they work with <c>docker exec</c> too.
/// </summary>
/// <remarks>
/// A word that does not start with <c>-</c> belongs to the command. An argument <c>--Key=value</c> is configuration, as for
/// the server itself (<c>--Stratos:DataDir=/data</c>); a flag without <c>=</c> belongs to the command.
/// </remarks>
internal static partial class CommandLine
{
    private const string Usage = """
        Usage: Stratos.MediaServer <command> [--Key=value ...]

        Commands (they run against the server's data directory; add --Stratos:DataDir=<dir> or set STRATOS_DATA_DIR as for the server):
          identity show                    The server's identifier and public key.
          keys list                        The server's signing keys: key ID, algorithm, and what each one signs.
          keys add                         Adds a new signing key that signs nothing yet.
          keys activate <key-id> <purpose> Makes a key the one that signs for a purpose (token, stream, checkpoint, catalog).
                                           Takes effect when the server starts next.
          urls                             The addresses clients can use on this network.
          scan <library> [--full]          Scans a library (name or identifier) now and prints what changed.
          plugins list                     The plugins and whether they are enabled.
          diag export [<file>]             Writes a diagnostics bundle (a zip: versions, FFmpeg, libraries, settings and the end of
                                           the logs) with secrets, tokens, e-mail addresses and folder names removed.
          audit verify [--checkpoint <file>]
                                           Verifies the audit trail: its hash chain, its redactions and its signed checkpoints.
                                           With a checkpoint file kept off the server it also notices a cut-off end.
                                           Exit code 0 when intact, 1 when broken.
          audit checkpoint [<file>]        Signs a checkpoint of the audit trail now (when it changed) and writes the newest
                                           one to the file, or prints it. Keep the file somewhere other than this server.
          backup create [<file>] [--passphrase-stdin]
                                           Writes an encrypted backup (database, identity, keys, settings) to the file, or to
                                           the data directory's backups folder. The passphrase is asked for twice, or read from
                                           the first line of standard input. A lost passphrase is a lost backup.
          backup restore <file> [--passphrase-stdin]
                                           Restores a backup onto a fresh data directory (it refuses one that holds a server).
                                           Run it before the server's first start on the new machine.
          import plex <library.db> --dry-run [<mapping.json>]
                                           Reads a copy of a Plex library database (read-only; never the live file) and prints
                                           what an import would do, as counts: items matched by which rule, watch states, markers,
                                           collections, playlists, posters. Changes nothing. The mapping file names where Plex's
                                           folders are in Stratos and which Plex account is which profile (see the docs).
          admin set-owner <email>
                                           Recovery for a server with no owner: makes a server-admin account the owner. Refuses
                                           when the server has an owner (use the ownership transfer in the Server Manager).
          admin reset-password <email> [--password-stdin]
                                           Sets a new password for an account and ends all its sign-ins. The password is asked
                                           for twice without echo, or read from the first line of standard input with
                                           --password-stdin (docker exec -i). It is never printed and never an argument.
        """;

    private static readonly string[] _commands = ["identity", "keys", "urls", "scan", "plugins", "admin", "diag", "audit", "backup", "import"];

    private const string UsageWithHelp = Usage + "\n\nAbout the audit trail: " + AuditVerifier.HelpText;

    /// <summary>Tells whether the command line names an admin command instead of starting the server.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns><c>true</c> when the first argument is the name of a command.</returns>
    public static bool IsCommand(string[] args) => args.Length > 0 && _commands.Contains(args[0], StringComparer.Ordinal);

    /// <summary>Runs the command.</summary>
    /// <param name="args">The command-line arguments; <see cref="IsCommand"/> is <c>true</c> for them.</param>
    /// <param name="input">Standard input.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="interactive">Whether a person types at a terminal, so that a password can be asked for.</param>
    /// <param name="cancellationToken">Token to cancel a long command such as a scan.</param>
    /// <returns>0 on success, 2 for a wrong command line, 1 when the command failed.</returns>
    public static async Task<int> RunAsync(string[] args, TextReader input, TextWriter output, TextWriter error, bool interactive, CancellationToken cancellationToken = default)
    {
        var words = args.Where(arg => !arg.StartsWith('-')).ToArray();
        var flags = args.Where(arg => arg.StartsWith("--", StringComparison.Ordinal) && !arg.Contains('=', StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var settings = args.Where(arg => arg.StartsWith("--", StringComparison.Ordinal) && arg.Contains('=', StringComparison.Ordinal)).ToArray();

        var shape = (words.Length, words[0], words.Length > 1 ? words[1] : string.Empty);
        return shape switch
        {
            (2, "identity", "show") => await WithHostAsync(settings, error, ShowIdentityAsync(output), cancellationToken).ConfigureAwait(false),
            (2, "keys", "list") => await WithHostAsync(settings, error, KeysAsync(ring => ListKeys(ring, output)), cancellationToken).ConfigureAwait(false),
            (2, "keys", "add") => await WithHostAsync(settings, error, KeysAsync(ring => AddKey(ring, output), save: true), cancellationToken).ConfigureAwait(false),
            (4, "keys", "activate") => await WithHostAsync(settings, error, KeysAsync(ring => ActivateKey(ring, words[2], words[3], output, error), save: true), cancellationToken).ConfigureAwait(false),
            (1, "urls", _) => await WithHostAsync(settings, error, ShowUrlsAsync(output), cancellationToken).ConfigureAwait(false),
            (2, "plugins", "list") => await WithHostAsync(settings, error, ListPluginsAsync(output), cancellationToken).ConfigureAwait(false),
            (2, "scan", _) => await WithHostAsync(settings, error, ScanAsync(words[1], flags.Contains("--full"), output, error), cancellationToken).ConfigureAwait(false),
            (>= 2, "diag", "export") => await ExportDiagnosticsAsync(words.Length > 2 ? words[2] : null, settings, output, error, cancellationToken).ConfigureAwait(false),
            (2, "audit", "verify") when !flags.Contains("--checkpoint") => await WithHostAsync(settings, error, VerifyAuditAsync(null, output, error), cancellationToken).ConfigureAwait(false),
            (3, "audit", "verify") when flags.Contains("--checkpoint") => await WithHostAsync(settings, error, VerifyAuditAsync(words[2], output, error), cancellationToken).ConfigureAwait(false),
            (>= 2 and <= 3, "audit", "checkpoint") => await WithHostAsync(settings, error, CheckpointAuditAsync(words.Length > 2 ? words[2] : null, output), cancellationToken).ConfigureAwait(false),
            (>= 2 and <= 3, "backup", "create") => await BackupAsync(create: true, words.Length > 2 ? words[2] : null, flags.Contains("--passphrase-stdin"), settings, input, output, error, interactive, cancellationToken).ConfigureAwait(false),
            (3, "backup", "restore") => await BackupAsync(create: false, words[2], flags.Contains("--passphrase-stdin"), settings, input, output, error, interactive, cancellationToken).ConfigureAwait(false),
            (>= 3 and <= 4, "import", "plex") when flags.Contains("--dry-run") => await WithHostAsync(settings, error, ImportPlexDryRunAsync(words[2], words.Length > 3 ? words[3] : null, output, error), cancellationToken).ConfigureAwait(false),
            (3, "admin", "reset-password") => await ResetPasswordAsync(words[2], flags.Contains("--password-stdin"), settings, input, output, error, interactive, cancellationToken).ConfigureAwait(false),
            (3, "admin", "set-owner") => await SetOwnerAsync(words[2], settings, output, error, cancellationToken).ConfigureAwait(false),
            _ => Fail(error, UsageWithHelp),
        };
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine(message);
        return 2;
    }

    /// <summary>Builds the host without starting it, migrates the database, and runs the command inside it.</summary>
    private static async Task<int> WithHostAsync(string[] settings, TextWriter error, Func<WebApplication, CancellationToken, Task<int>> command, CancellationToken cancellationToken)
    {
        try
        {
            await using var app = BuildHost(settings);
            await StratosHost.MigrateAsync(app, cancellationToken).ConfigureAwait(false);
            return await command(app, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OptionsValidationException or MigrationFailedException or PluginConfigurationException or ServerIdentityException)
        {
            await error.WriteLineAsync($"Stratos could not start: {exception.Message}").ConfigureAwait(false);
            return 1;
        }
    }

    // The log shows warnings only, except the lines of this class: those are the audit trail.
    private static WebApplication BuildHost(string[] settings) => StratosHost.Build(StratosHost.CreateBuilder(
    [
        "--Logging:LogLevel:Default=Warning",
        $"--Logging:LogLevel:{typeof(CommandLine).FullName}=Information",
        .. settings,
    ]));

    private static Func<WebApplication, CancellationToken, Task<int>> ShowIdentityAsync(TextWriter output) => (app, _) =>
    {
        var identity = app.Services.GetRequiredService<IServerIdentity>();
        output.WriteLine($"Server ID:  {identity.Id}");
        output.WriteLine($"Public key: {identity.PublicKey}");
        return Task.FromResult(0);
    };

    // The command opens the key ring file itself; a running server reads it again only when it starts.
    private static Func<WebApplication, CancellationToken, Task<int>> KeysAsync(Func<ServerKeyRing, int> command, bool save = false) => (app, _) =>
    {
        // Loading the identity creates the key ring from server.key when it is not there yet.
        app.Services.GetRequiredService<ServerIdentity>();
        var protection = app.Services.GetRequiredService<IDataProtectionProvider>();
        var directory = Path.Combine(app.Services.GetRequiredService<IOptions<StratosOptions>>().Value.DataDir, ServerIdentity.DirectoryName);
        using var ring = ServerKeyRing.Open(directory, () => throw new InvalidOperationException("The key ring exists once the identity is loaded."), protection);
        var result = command(ring);
        if (result == 0 && save)
        {
            ring.Save(directory, protection);
        }

        return Task.FromResult(result);
    };

    private static int ListKeys(ServerKeyRing ring, TextWriter output)
    {
        foreach (var entry in ring.Entries)
        {
            var activeFor = entry.ActiveFor.Count == 0 ? "inactive" : string.Join(", ", entry.ActiveFor.Order().Select(Lower));
            output.WriteLine($"{entry.KeyId}  {entry.Algorithm}  {activeFor}");
        }

        return 0;
    }

    private static int AddKey(ServerKeyRing ring, TextWriter output)
    {
        var entry = ring.AddKey();
        output.WriteLine($"Added key {entry.KeyId} ({entry.Algorithm}); it signs nothing until 'keys activate {entry.KeyId} <purpose>'.");
        return 0;
    }

    private static int ActivateKey(ServerKeyRing ring, string keyId, string purposeName, TextWriter output, TextWriter error)
    {
        if (!Enum.TryParse<KeyPurpose>(purposeName, ignoreCase: true, out var purpose) || !Enum.IsDefined(purpose) || int.TryParse(purposeName, CultureInfo.InvariantCulture, out _))
        {
            return Fail(error, $"Unknown purpose '{purposeName}'. Use one of: {string.Join(", ", Enum.GetValues<KeyPurpose>().Select(Lower))}.");
        }

        if (!ring.Activate(keyId, purpose))
        {
            error.WriteLine($"No key has the ID '{keyId}'. 'keys list' shows them.");
            return 1;
        }

        output.WriteLine($"Key {keyId} now signs for {Lower(purpose)}, from the next start of the server.");
        return 0;
    }

    private static string Lower(KeyPurpose purpose) => JsonNamingPolicy.CamelCase.ConvertName(purpose.ToString());

    private static Func<WebApplication, CancellationToken, Task<int>> ShowUrlsAsync(TextWriter output) => (app, _) =>
    {
        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var port = configuration.GetValue<int?>($"{StratosOptions.SectionName}:{nameof(StratosOptions.HttpPort)}") ?? StratosOptions.DefaultHttpPort;
        var ownPorts = BuiltInPlugins.GetOwnPorts(app.Services.GetRequiredService<PluginCatalog>(), configuration);
        var addresses = LocalUrls.GetInterfaceAddresses();
        output.WriteLine("Stratos:");
        output.WriteLine($"  http://localhost:{port.ToString(CultureInfo.InvariantCulture)}");
        foreach (var url in LocalUrls.Build([$"http://*:{port.ToString(CultureInfo.InvariantCulture)}"], ownPorts, addresses))
        {
            output.WriteLine($"  {url}");
        }

        foreach (var ownPort in ownPorts)
        {
            output.WriteLine("Jellyfin-compatible apps:");
            output.WriteLine($"  http://localhost:{ownPort.ToString(CultureInfo.InvariantCulture)}");
            foreach (var url in LocalUrls.Build([$"http://*:{ownPort.ToString(CultureInfo.InvariantCulture)}"], [], addresses))
            {
                output.WriteLine($"  {url}");
            }
        }

        return Task.FromResult(0);
    };

    private static Func<WebApplication, CancellationToken, Task<int>> ListPluginsAsync(TextWriter output) => (app, _) =>
    {
        foreach (var plugin in app.Services.GetRequiredService<PluginCatalog>().Plugins.OrderBy(each => each.Descriptor.Id, StringComparer.Ordinal))
        {
            output.WriteLine($"{plugin.Descriptor.Id,-16} {plugin.Descriptor.Version,-10} {plugin.Descriptor.Kind,-10} {plugin.State}");
        }

        return Task.FromResult(0);
    };

    private static Func<WebApplication, CancellationToken, Task<int>> ScanAsync(string library, bool full, TextWriter output, TextWriter error) => async (app, cancellationToken) =>
    {
        await using var scope = app.Services.CreateAsyncScope();
        var libraries = await scope.ServiceProvider.GetRequiredService<ILibraryQueries>().ListAsync(cancellationToken).ConfigureAwait(false);
        var found = libraries.Where(each => each.Id.ToString().Equals(library, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (found.Length == 0)
        {
            found = [.. libraries.Where(each => each.Name.Equals(library, StringComparison.OrdinalIgnoreCase))];
        }

        if (found.Length != 1)
        {
            await error.WriteLineAsync(found.Length == 0
                ? $"No library '{library}'. Libraries: {string.Join(", ", libraries.Select(each => each.Name))}"
                : $"More than one library is called '{library}'; use its identifier.").ConfigureAwait(false);
            return 1;
        }

        var result = await scope.ServiceProvider.GetRequiredService<LibraryScanService>()
            .ScanAsync(new ScanRequest(found[0].Id, full ? ScanMode.Full : ScanMode.Incremental), cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            await error.WriteLineAsync(result.Error.Message).ConfigureAwait(false);
            return 1;
        }

        var summary = result.Value;
        await output.WriteLineAsync($"{found[0].Name}: {summary.Added} added, {summary.Updated} updated, {summary.MarkedMissing} missing, {summary.Returned} returned, {summary.Removed} removed, {summary.Unresolved} not recognised.").ConfigureAwait(false);
        if (summary.OfflineRoots.Count > 0)
        {
            await output.WriteLineAsync($"{summary.OfflineRoots.Count} root(s) could not be read (or were held back by the mass-missing guard); nothing in them was changed.").ConfigureAwait(false);
        }

        return 0;
    };

    private static Func<WebApplication, CancellationToken, Task<int>> VerifyAuditAsync(string? checkpointFile, TextWriter output, TextWriter error) => async (app, cancellationToken) =>
    {
        AuditCheckpoint? external = null;
        if (checkpointFile is not null)
        {
            string text;
            try
            {
                text = await File.ReadAllTextAsync(checkpointFile, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                await error.WriteLineAsync($"The checkpoint file '{checkpointFile}' cannot be read: {exception.Message}").ConfigureAwait(false);
                return 1;
            }

            var parsed = AuditCheckpoints.FromFile(text);
            if (parsed.IsFailure)
            {
                await error.WriteLineAsync($"'{checkpointFile}': {parsed.Error.Message}").ConfigureAwait(false);
                return 1;
            }

            external = parsed.Value;
        }

        var result = await app.Services.GetRequiredService<AuditVerifier>().VerifyAsync(external, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            await error.WriteLineAsync(result.Error.Message).ConfigureAwait(false);
            return 1;
        }

        var verification = result.Value;
        await output.WriteLineAsync(verification.Intact
            ? $"Audit trail intact: {verification.EntriesChecked} entries checked (up to {verification.LastVerifiedSeq}), {verification.CheckpointsChecked} checkpoint(s), {verification.RedactedCount} redacted."
            : $"Audit trail BROKEN at entry {verification.FirstBrokenSeq}: {Describe(verification.Reason)}").ConfigureAwait(false);
        foreach (var alarm in verification.Alarms)
        {
            await output.WriteLineAsync($"Alarm: {alarm.CurrentCount} entries up to {alarm.CheckpointSeq} are redacted now; the checkpoint there signed {alarm.SignedCount}.").ConfigureAwait(false);
        }

        if (external is null)
        {
            await output.WriteLineAsync("Without a checkpoint file kept off the server, a cut-off end of the trail cannot be noticed (--checkpoint <file>).").ConfigureAwait(false);
        }

        var details = JsonSerializer.Serialize(new
        {
            intact = verification.Intact,
            firstBrokenSeq = verification.FirstBrokenSeq,
            reason = verification.Reason?.ToString(),
            externalCheckpoint = external is not null,
            alarms = verification.Alarms.Count,
        });
        await app.Services.GetRequiredService<IAuditWriter>().WriteAsync(
            AuditTrail.Basic, AuditEventTypes.VerifyRun, verification.Intact ? AuditResult.Success : AuditResult.Failure, AuditActorKind.Cli,
            new AuditWriteOptions { DetailsJson = details }, cancellationToken).ConfigureAwait(false);
        return verification.Intact ? 0 : 1;
    };

    private static string Describe(AuditBreakReason? reason) => reason switch
    {
        AuditBreakReason.EntryChanged => "the entry was changed.",
        AuditBreakReason.LinkBroken => "the entry does not follow the one before it (reordered or replaced).",
        AuditBreakReason.EntriesMissing => "entries from here on are missing, and no purge accounts for them.",
        AuditBreakReason.RedactionUnrecorded => "the entry is marked redacted, but no erasure recorded it.",
        AuditBreakReason.RedactionMismatch => "the redacted entry was changed after its erasure.",
        AuditBreakReason.CheckpointSignatureInvalid => "the checkpoint there is not signed by this server.",
        AuditBreakReason.CheckpointMismatch => "the checkpoint there signed a different entry.",
        AuditBreakReason.TailMissing => "the trail ends before a signed checkpoint: its end was cut off.",
        AuditBreakReason.AnchorTooEarly => "a purge record replaces the checkpoint's entry too soon after the checkpoint for a real purge: entries were deleted and the record forged.",
        _ => "unknown.",
    };

    private static Func<WebApplication, CancellationToken, Task<int>> CheckpointAuditAsync(string? file, TextWriter output) => async (app, cancellationToken) =>
    {
        await app.Services.GetRequiredService<AuditCheckpointWriter>().WriteAsync(cancellationToken).ConfigureAwait(false);
        var latest = await app.Services.GetRequiredService<IAuditCheckpointStore>().ReadLatestAsync(cancellationToken).ConfigureAwait(false);
        if (latest is null)
        {
            await output.WriteLineAsync("The audit trail is empty; there is nothing to sign yet.").ConfigureAwait(false);
            return 1;
        }

        var text = AuditCheckpoints.ToFile(latest);
        if (file is null)
        {
            await output.WriteLineAsync(text).ConfigureAwait(false);
            return 0;
        }

        await File.WriteAllTextAsync(file, text, cancellationToken).ConfigureAwait(false);
        await output.WriteLineAsync($"Wrote the checkpoint of entry {latest.Seq} to {Path.GetFullPath(file)}. Keep a copy somewhere other than this server.").ConfigureAwait(false);
        return 0;
    };

    private static Task<int> ExportDiagnosticsAsync(string? file, string[] settings, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        return WithHostAsync(settings, error, async (app, ct) =>
        {
            var now = app.Services.GetRequiredService<TimeProvider>().GetUtcNow();
            var path = Path.GetFullPath(file ?? string.Create(CultureInfo.InvariantCulture, $"stratos-diagnostics-{now:yyyyMMdd-HHmmss}.zip"));
            await DiagnosticsBundle.WriteAsync(app, path, now, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"Wrote {path}").ConfigureAwait(false);
            await output.WriteLineAsync("It holds no passwords, tokens, keys or e-mail addresses, and folder names are replaced; read summary.txt and the logs before you send it.").ConfigureAwait(false);
            return 0;
        }, cancellationToken);
    }

    // Backup and restore do not build the host: a restore must run before the first start, and neither needs the database migrated.
    private static async Task<int> BackupAsync(bool create, string? file, bool fromInput, string[] settings, TextReader input, TextWriter output, TextWriter error, bool interactive, CancellationToken cancellationToken)
    {
        var passphrase = fromInput ? PasswordPrompt.ReadLine(input) : interactive ? PasswordPrompt.ReadConfirmed(error, "passphrase") : null;
        if (string.IsNullOrEmpty(passphrase))
        {
            await error.WriteLineAsync(fromInput || interactive
                ? "No passphrase was entered, or the two entries differ."
                : "There is no terminal to ask on. Pipe the passphrase in and add --passphrase-stdin.").ConfigureAwait(false);
            return 2;
        }

        var configuration = StratosHost.CreateBuilder(settings).Configuration;
        var dataDir = DataDirResolver.Resolve(configuration[$"{StratosOptions.SectionName}:{nameof(StratosOptions.DataDir)}"]);
        var provider = configuration[$"{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.Provider)}"];
        if (!string.IsNullOrEmpty(provider) && !string.Equals(provider, DatabaseOptions.DefaultProvider, StringComparison.OrdinalIgnoreCase))
        {
            await error.WriteLineAsync(BackupErrors.ProviderNotSupported.Message).ConfigureAwait(false);
            return 1;
        }

        var configured = configuration[$"{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.ConnectionString)}"];
        var databaseFile = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(dataDir, SqliteDatabase.FolderName, SqliteDatabase.FileName)
            : SqliteDatabase.FileOf(configured);
        if (create)
        {
            if (!File.Exists(databaseFile))
            {
                await error.WriteLineAsync($"There is no Stratos server data in '{dataDir}'. Run this on the machine (or in the container) of the server, with the server's data directory ({DataDirResolver.EnvironmentVariable} or --Stratos:DataDir).").ConfigureAwait(false);
                return 1;
            }

            var now = TimeProvider.System.GetUtcNow();
            var path = Path.GetFullPath(file ?? Path.Combine(dataDir, ServerBackup.FolderName, string.Create(CultureInfo.InvariantCulture, $"stratos-backup-{now:yyyyMMdd-HHmmss}.sbk")));
            var made = await ServerBackup.CreateAsync(dataDir, databaseFile, path, passphrase, now, cancellationToken).ConfigureAwait(false);
            if (made.IsFailure)
            {
                await error.WriteLineAsync(made.Error.Message).ConfigureAwait(false);
                return 1;
            }

            await output.WriteLineAsync($"Wrote {path}").ConfigureAwait(false);
            await output.WriteLineAsync("It is encrypted with your passphrase and holds the server's private key. Keep it somewhere other than this server. If you lose the passphrase, the backup cannot be opened by anyone.").ConfigureAwait(false);
            return 0;
        }

        var restored = await ServerBackup.RestoreAsync(Path.GetFullPath(file!), dataDir, databaseFile, passphrase, cancellationToken).ConfigureAwait(false);
        if (restored.IsFailure)
        {
            await error.WriteLineAsync(restored.Error.Message).ConfigureAwait(false);
            return 1;
        }

        await output.WriteLineAsync($"Restored into '{dataDir}'. Start the server; it keeps the identity, accounts and watch state of the backup.").ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> ResetPasswordAsync(string email, bool fromInput, string[] settings, TextReader input, TextWriter output, TextWriter error, bool interactive, CancellationToken cancellationToken)
    {
        var password = fromInput ? PasswordPrompt.ReadLine(input) : interactive ? PasswordPrompt.ReadConfirmed(error) : null;
        if (string.IsNullOrEmpty(password))
        {
            await error.WriteLineAsync(fromInput || interactive
                ? "No password was entered, or the two entries differ."
                : "There is no terminal to ask on. Pipe the password in and add --password-stdin.").ConfigureAwait(false);
            return 2;
        }

        // Only on the machine that holds the server's data: a wrong data directory must not create an empty server.
        var configuration = StratosHost.CreateBuilder(settings).Configuration;
        var dataDir = DataDirResolver.Resolve(configuration[$"{StratosOptions.SectionName}:{nameof(StratosOptions.DataDir)}"]);
        if (!File.Exists(Path.Combine(dataDir, ServerIdentity.DirectoryName, ServerIdentity.KeyFileName)))
        {
            await error.WriteLineAsync($"There is no Stratos server data in '{dataDir}'. Run this on the machine (or in the container) of the server, with the server's data directory ({DataDirResolver.EnvironmentVariable} or --Stratos:DataDir).").ConfigureAwait(false);
            return 1;
        }

        return await WithHostAsync(settings, error, async (app, ct) =>
        {
            await using var scope = app.Services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<ResetPasswordHandler>().HandleAsync(email, password, ct).ConfigureAwait(false);
            if (result.IsFailure)
            {
                await error.WriteLineAsync(result.Error.Message).ConfigureAwait(false);
                return 1;
            }

            // The audit line carries the account, never the password.
            var user = Environment.UserName;
            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(CommandLine).FullName!);
            LogPasswordReset(logger, result.Value, user);
            await output.WriteLineAsync($"The password of {email} was changed and all its sign-ins were ended. Access tokens that were already issued stop working within 15 minutes.").ConfigureAwait(false);
            return 0;
        }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> SetOwnerAsync(string email, string[] settings, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        // Only on the machine that holds the server's data: a wrong data directory must not create an empty server.
        var configuration = StratosHost.CreateBuilder(settings).Configuration;
        var dataDir = DataDirResolver.Resolve(configuration[$"{StratosOptions.SectionName}:{nameof(StratosOptions.DataDir)}"]);
        if (!File.Exists(Path.Combine(dataDir, ServerIdentity.DirectoryName, ServerIdentity.KeyFileName)))
        {
            await error.WriteLineAsync($"There is no Stratos server data in '{dataDir}'. Run this on the machine (or in the container) of the server, with the server's data directory ({DataDirResolver.EnvironmentVariable} or --Stratos:DataDir).").ConfigureAwait(false);
            return 1;
        }

        return await WithHostAsync(settings, error, async (app, ct) =>
        {
            await using var scope = app.Services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<SetOwnerHandler>().HandleAsync(email, ct).ConfigureAwait(false);
            if (result.IsFailure)
            {
                await error.WriteLineAsync(result.Error.Code == "account.notFound" ? $"No account has the address {email}." : result.Error.Message).ConfigureAwait(false);
                return 1;
            }

            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(CommandLine).FullName!);
            LogOwnerSet(logger, result.Value, Environment.UserName);
            await output.WriteLineAsync($"{email} is now the owner of the server.").ConfigureAwait(false);
            return 0;
        }, cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Account {AccountId} was made the owner of the server from the command line by the operating-system user '{User}'.")]
    private static partial void LogOwnerSet(ILogger logger, Guid accountId, string user);

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Password of account {AccountId} was reset from the command line by the operating-system user '{User}'. All its sign-ins ended.")]
    private static partial void LogPasswordReset(ILogger logger, Guid accountId, string user);
}
