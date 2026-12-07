// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Extensions.Logging;
using Serilog.Formatting.Compact;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Logging;

/// <summary>Logging for the host: Serilog behind the standard <c>ILogger</c> API.</summary>
internal static class LoggingExtensions
{
    /// <summary>The name pattern of the log files; Serilog inserts the date before the extension.</summary>
    public const string LogFileName = "stratos-.log";

    /// <summary>The category of ASP.NET Core's "Request starting" and "Request finished" lines.</summary>
    public const string RequestLineCategory = "Microsoft.AspNetCore.Hosting.Diagnostics";

    private const string ConsoleTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    /// <summary>
    /// Replaces the default logging providers with one Serilog provider that writes to the console and to a rolling
    /// daily file in <see cref="StratosOptions.LogDir"/> (one compact JSON object per line), at most
    /// <see cref="StratosOptions.LogMaxFileMegabytes"/> MB per file and kept <see cref="StratosOptions.LogRetainDays"/> days (D-40).
    /// </summary>
    /// <remarks>
    /// The levels still come from the <c>Logging:LogLevel</c> configuration, so there is one place to change them, with
    /// one exception: the request lines of <see cref="RequestLineCategory"/> stay at <c>Warning</c> whatever is
    /// configured, because they quote the whole URL and Jellyfin apps send their token in it (<c>api_key</c>, JFC-02).
    /// Providers that code adds afterwards (tests, for example) keep working next to this one.
    /// </remarks>
    /// <param name="builder">The builder of the host.</param>
    /// <returns><paramref name="builder"/>, for chaining.</returns>
    public static WebApplicationBuilder AddStratosLogging(this WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();

        // Added after the configuration's rules, so it wins over any level an admin sets for this category or above it.
        builder.Logging.AddFilter(RequestLineCategory, LogLevel.Warning);

        // A factory, because the log directory is only known once the options are resolved.
        builder.Services.AddSingleton<ILoggerProvider>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<StratosOptions>>().Value;
            var logDir = settings.LogDir;
            var logger = new LoggerConfiguration()
                .MinimumLevel.Verbose()
                .Enrich.FromLogContext()
                .WriteTo.Console(outputTemplate: ConsoleTemplate, formatProvider: CultureInfo.InvariantCulture)
                .WriteTo.File(
                    new CompactJsonFormatter(),
                    Path.Combine(logDir, LogFileName),
                    rollingInterval: RollingInterval.Day,
                    fileSizeLimitBytes: settings.LogMaxFileMegabytes * 1024L * 1024L,
                    rollOnFileSizeLimit: true,
                    retainedFileCountLimit: null,
                    retainedFileTimeLimit: TimeSpan.FromDays(settings.LogRetainDays))
                .CreateLogger();
            return new SerilogLoggerProvider(logger, dispose: true);
        });
        return builder;
    }
}
