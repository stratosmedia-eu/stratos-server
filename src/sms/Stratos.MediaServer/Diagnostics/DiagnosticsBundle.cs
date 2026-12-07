// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Options;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Server;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Logging;
using Stratos.MediaServer.Plugins;

namespace Stratos.MediaServer.Diagnostics;

/// <summary>
/// Writes the diagnostics bundle (ADM-02): one zip with the facts a support request needs, and nothing that can be misused.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is in it:</b> <c>summary.txt</c> (versions, system, plugins, FFmpeg and what it can do, libraries and their
/// roots' state), <c>configuration.txt</c> (the effective settings), and the tail of the newest log files under
/// <c>logs/</c>.
/// </para>
/// <para>
/// <b>What is never in it:</b> files copied from the data directory (the identity key, the Data Protection keys, the stored
/// share credentials, the database, <c>secrets.env</c>) are never read. Every text goes through <see cref="Redactor"/>;
/// a setting whose key looks like a secret is masked whatever its value is; the data, cache, log and library folders appear
/// as <c>&lt;data&gt;</c>, <c>&lt;cache&gt;</c>, <c>&lt;logs&gt;</c>, and <c>&lt;root N&gt;</c>. The person still reads the bundle before sending it.
/// </para>
/// </remarks>
internal static class DiagnosticsBundle
{
    /// <summary>The newest log files that are included.</summary>
    public const int MaxLogFiles = 3;

    /// <summary>The last lines of each log file that are included.</summary>
    public const int MaxLogLines = 2000;

    private static readonly string[] _configurationSections = ["Stratos", "Plugins", "Database", "Logging", "Kestrel", "Serilog", "AllowedHosts", "urls"];

    /// <summary>Writes the bundle to a file.</summary>
    /// <param name="app">The built and migrated host (not started).</param>
    /// <param name="outputPath">Where the zip goes; an existing file is replaced.</param>
    /// <param name="now">The time to put in the bundle.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the file is written.</returns>
    public static async Task WriteAsync(WebApplication app, string outputPath, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var temporary = outputPath + ".tmp";
        await using (var file = File.Create(temporary))
        {
            await WriteToAsync(app.Services, file, now, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temporary, outputPath, overwrite: true);
    }

    /// <summary>Writes the bundle to a stream (the admin's download, OPS-02).</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="output">Where the zip goes; it stays open.</param>
    /// <param name="now">The time to put in the bundle.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the zip is written.</returns>
    public static async Task WriteToAsync(IServiceProvider services, Stream output, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var options = services.GetRequiredService<IOptions<StratosOptions>>().Value;
        await using var scope = services.CreateAsyncScope();
        var libraries = await scope.ServiceProvider.GetRequiredService<ILibraryQueries>().ListAsync(cancellationToken).ConfigureAwait(false);
        var folders = new List<(string Path, string Label)>
        {
            (options.DataDir, "<data>"),
            (options.CacheDir, "<cache>"),
            (options.LogDir, "<logs>"),
            (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<home>"),
        };
        var rootNumber = 0;
        foreach (var location in libraries.SelectMany(library => library.Roots ?? []).Select(root => root.Location).Distinct(StringComparer.Ordinal))
        {
            folders.Add((location.StartsWith("smb://", StringComparison.OrdinalIgnoreCase) ? location : Path.GetFullPath(location), $"<root {++rootNumber}>"));
        }

        var redactor = new Redactor(folders);
        var ffmpeg = await services.GetRequiredService<IFfmpegProvider>().GetAsync(cancellationToken).ConfigureAwait(false);

        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        await AddAsync(zip, "summary.txt", Summary(services, libraries, ffmpeg, now, redactor), cancellationToken).ConfigureAwait(false);
        await AddAsync(zip, "configuration.txt", Configuration(services.GetRequiredService<IConfiguration>(), redactor), cancellationToken).ConfigureAwait(false);
        foreach (var log in Directory.Exists(options.LogDir)
            ? new DirectoryInfo(options.LogDir).GetFiles(LoggingExtensions.LogFileName.Replace("-", "*", StringComparison.Ordinal)).OrderByDescending(each => each.Name, StringComparer.Ordinal).Take(MaxLogFiles)
            : [])
        {
            await AddAsync(zip, "logs/" + log.Name, ReadTail(log.FullName, redactor), cancellationToken).ConfigureAwait(false);
        }
    }

    private static string Summary(IServiceProvider services, IReadOnlyList<Stratos.Sdk.Libraries.LibraryDto> libraries, FfmpegDiscovery ffmpeg, DateTimeOffset now, Redactor redactor)
    {
        var text = new StringBuilder();
        text.AppendLine("Stratos diagnostics bundle");
        text.AppendLine(CultureInfo.InvariantCulture, $"Created (UTC):  {now.UtcDateTime:yyyy-MM-dd HH:mm:ss}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Server version: {services.GetRequiredService<IServerDescription>().Version}");
        text.AppendLine(CultureInfo.InvariantCulture, $".NET:           {RuntimeInformation.FrameworkDescription}");
        text.AppendLine(CultureInfo.InvariantCulture, $"System:         {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture}), {Environment.ProcessorCount} processors");
        text.AppendLine(CultureInfo.InvariantCulture, $"In a container: {string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase)}");
        text.AppendLine();
        text.AppendLine("Plugins:");
        foreach (var plugin in services.GetRequiredService<PluginCatalog>().Plugins.OrderBy(each => each.Descriptor.Id, StringComparer.Ordinal))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {plugin.Descriptor.Id} {plugin.Descriptor.Version} ({plugin.Descriptor.Kind}) {plugin.State}");
        }

        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"FFmpeg: {ffmpeg.Status}. {redactor.Redact(ffmpeg.Message)}");
        if (ffmpeg.Toolchain is { } toolchain)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  Version: {redactor.Redact(toolchain.Version)}");
            text.AppendLine(CultureInfo.InvariantCulture, $"  Found by: {redactor.Redact(toolchain.Source)}");
            text.AppendLine(CultureInfo.InvariantCulture, $"  Hardware acceleration: {(toolchain.Capabilities.HwAccels.Count == 0 ? "none" : string.Join(", ", toolchain.Capabilities.HwAccels))}");
            text.AppendLine(CultureInfo.InvariantCulture, $"  Encoders: {toolchain.Capabilities.Encoders.Count}, decoders: {toolchain.Capabilities.Decoders.Count}");
            text.AppendLine(CultureInfo.InvariantCulture, $"  Hardware encoders: {string.Join(", ", toolchain.Capabilities.Encoders.Where(IsHardwareEncoder).Order(StringComparer.Ordinal))}");
        }

        text.AppendLine();
        text.AppendLine("Libraries:");
        foreach (var library in libraries)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {redactor.Redact(library.Name)} ({library.MediaType}), last scan {library.LastScanAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "never"}");
            foreach (var root in library.Roots ?? [])
            {
                var state = root.OfflineSince is { } since ? $"OFFLINE since {since.UtcDateTime:yyyy-MM-dd HH:mm}" : "online";
                text.AppendLine(CultureInfo.InvariantCulture, $"    {root.Kind} {redactor.Redact(root.Location)}: {state}");
            }
        }

        return text.ToString();
    }

    private static bool IsHardwareEncoder(string name) =>
        name.Contains("nvenc", StringComparison.Ordinal) || name.Contains("qsv", StringComparison.Ordinal)
        || name.Contains("vaapi", StringComparison.Ordinal) || name.Contains("videotoolbox", StringComparison.Ordinal)
        || name.Contains("amf", StringComparison.Ordinal);

    private static string Configuration(IConfiguration configuration, Redactor redactor)
    {
        var text = new StringBuilder();
        text.AppendLine("Effective configuration (secrets masked, folders replaced):");
        foreach (var (key, value) in configuration.AsEnumerable()
            .Where(pair => pair.Value is not null && _configurationSections.Any(section => pair.Key.Equals(section, StringComparison.OrdinalIgnoreCase) || pair.Key.StartsWith(section + ":", StringComparison.OrdinalIgnoreCase)))
            .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{key} = {(Redactor.IsSecretKey(key) ? Redactor.Mask : MaskLooseAbsolutePath(redactor.Redact(value!)))}");
        }

        return text.ToString();
    }

    // A folder that is none of the known ones (a mount point in a plugin's setting) still says which user or share it is.
    private static string MaskLooseAbsolutePath(string value) =>
        (value.StartsWith('/') && value.Length > 1 && !value.StartsWith("//", StringComparison.Ordinal)) || (value.Length > 2 && value[1] == ':' && value[2] is '\\' or '/')
            ? "<path>"
            : value;

    private static string ReadTail(string path, Redactor redactor)
    {
        var lines = new Queue<string>();

        // The newest file is being written by the server: open it for sharing.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            lines.Enqueue(line);
            if (lines.Count > MaxLogLines)
            {
                lines.Dequeue();
            }
        }

        return string.Join(Environment.NewLine, lines.Select(redactor.Redact)) + Environment.NewLine;
    }

    private static async Task AddAsync(ZipArchive zip, string name, string text, CancellationToken cancellationToken)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        await using var stream = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(new UTF8Encoding(false).GetBytes(text), cancellationToken).ConfigureAwait(false);
    }
}
