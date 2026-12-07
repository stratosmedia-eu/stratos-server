// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stratos.MediaEngine.Ffmpeg;

namespace Stratos.MediaEngine.Running;

/// <summary>
/// Decides once whether FFmpeg calls go through <c>sme</c> (ENG-SME-01): the setting says <c>sme</c>, the program is found, and
/// <c>sme --version</c> (or <c>-version</c>) answers. Anything else means FFmpeg directly, with one warning.
/// </summary>
/// <param name="options">The engine setting and the <c>sme</c> path.</param>
/// <param name="tools">Runs <c>sme --version</c> through the same process executor as every other call.</param>
/// <param name="logger">Receives the one warning, and the version when <c>sme</c> is on.</param>
/// <param name="environment">Reads an environment variable.</param>
/// <param name="fileExists">Tells whether a file exists.</param>
/// <param name="baseDirectory">The application directory, where a bundled <c>sme</c> would be.</param>
internal sealed partial class SmeSelector(
    IOptions<MediaEngineOptions> options,
    IToolRunner tools,
    ILogger<SmeSelector> logger,
    Func<string, string?> environment,
    Func<string, bool> fileExists,
    string baseDirectory)
{
    private static readonly string Extension = OperatingSystem.IsWindows() ? ".exe" : string.Empty;

    private readonly object _gate = new();
    private Task<SmeEngine?>? _engine;

    /// <summary>Gets the engine to use, or <see langword="null"/> when FFmpeg is called directly. Decided on the first call.</summary>
    /// <param name="cancellationToken">Token to stop waiting (the decision itself is not stopped).</param>
    /// <returns>The <c>sme</c> to put in front, or <see langword="null"/>.</returns>
    public Task<SmeEngine?> GetAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            // Not tied to the first caller's token: the decision belongs to everyone.
            _engine ??= Task.Run(() => DecideAsync(CancellationToken.None), CancellationToken.None);
            return _engine.WaitAsync(cancellationToken);
        }
    }

    private async Task<SmeEngine?> DecideAsync(CancellationToken cancellationToken)
    {
        var value = options.Value;
        if (string.Equals(value.Engine, MediaEngineOptions.EngineFfmpeg, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(value.Engine))
        {
            return null;
        }

        if (!string.Equals(value.Engine, MediaEngineOptions.EngineSme, StringComparison.OrdinalIgnoreCase))
        {
            LogUnknownEngine(value.Engine);
            return null;
        }

        var path = Locate(value);
        if (path is null)
        {
            LogNotFound();
            return null;
        }

        // sme's own flag first; the FFmpeg-style flag second, because sme takes FFmpeg's command line (and plain FFmpeg, as the
        // stand-in of the routing tests, knows only that one).
        var answer = await tools.RunAsync(path, ["--version"], cancellationToken).ConfigureAwait(false);
        if (answer is not { ExitCode: 0 })
        {
            answer = await tools.RunAsync(path, ["-version"], cancellationToken).ConfigureAwait(false);
        }

        if (answer is not { ExitCode: 0 })
        {
            LogNotStarted(path);
            return null;
        }

        var version = answer.StandardOutput.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "unknown";
        LogOn(path, version);
        return new SmeEngine(path, version);
    }

    private string? Locate(MediaEngineOptions value)
    {
        var explicitPath = !string.IsNullOrWhiteSpace(value.SmePath) ? value.SmePath : environment(MediaEngineOptions.SmeEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return InFolderOrSelf(explicitPath);
        }

        var bundled = Path.Combine(baseDirectory, "sme", "sme" + Extension);
        if (fileExists(bundled))
        {
            return bundled;
        }

        foreach (var folder in (environment("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(folder, "sme" + Extension);
            if (fileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    // A directory holds the executable; anything else is taken as the executable itself.
    private string? InFolderOrSelf(string path)
    {
        var inside = Path.Combine(path, "sme" + Extension);
        if (fileExists(inside))
        {
            return inside;
        }

        return fileExists(path) ? path : null;
    }

    [LoggerMessage(EventId = 2210, Level = LogLevel.Warning, Message = "The engine setting '{Engine}' is not known (ffmpeg or sme); FFmpeg is called directly")]
    private partial void LogUnknownEngine(string engine);

    [LoggerMessage(EventId = 2211, Level = LogLevel.Warning, Message = "Engine 'sme' is set, but sme was not found (set Stratos:MediaEngine:SmePath or STRATOS_SME_PATH); FFmpeg is called directly")]
    private partial void LogNotFound();

    [LoggerMessage(EventId = 2212, Level = LogLevel.Warning, Message = "Engine 'sme' is set, but {Path} did not start or did not answer --version or -version; FFmpeg is called directly")]
    private partial void LogNotStarted(string path);

    [LoggerMessage(EventId = 2213, Level = LogLevel.Information, Message = "FFmpeg calls go through sme {Version} ({Path}); this is experimental, and Stratos:MediaEngine:Engine=ffmpeg switches it off")]
    private partial void LogOn(string path, string version);
}
