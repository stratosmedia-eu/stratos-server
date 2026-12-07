// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.MediaInputs;

/// <summary>
/// The loopback media listener (NSRC-04): a second, private web server inside SMS that serves leased files of non-local
/// roots to FFmpeg on <c>http://127.0.0.1:{port}/</c>.
/// </summary>
/// <remarks>
/// <para>
/// It is its own Kestrel instance, not a route of the public app: bound to <c>127.0.0.1</c> on a port the operating
/// system picks, built from an empty configuration (no <c>Urls</c>, no <c>Kestrel</c> section, no environment
/// variables), with none of the public middleware. So no setting can put it on a public address, and it never shows up
/// in the server's public URLs.
/// </para>
/// <para>
/// It starts on the first request for a URL, so a server with local roots only never opens the port, and stops when
/// the host's services are disposed. Its framework logs are kept to warnings and above, so no request line (with its
/// token) reaches the log.
/// </para>
/// </remarks>
internal sealed partial class LoopbackMediaServer : IAsyncDisposable
{
    private readonly LoopbackMediaLeases _leases;
    private readonly Dictionary<StorageKind, IStorageProvider> _providers;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<LoopbackMediaServer> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WebApplication? _app;
    private Uri? _baseAddress;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="LoopbackMediaServer"/> class.</summary>
    /// <param name="leases">The open leases.</param>
    /// <param name="providers">The storage providers.</param>
    /// <param name="loggerFactory">The host's log, which the listener's own log lines go to.</param>
    public LoopbackMediaServer(LoopbackMediaLeases leases, IEnumerable<IStorageProvider> providers, ILoggerFactory loggerFactory)
    {
        _leases = leases;
        _providers = providers.ToDictionary(provider => provider.Kind);
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<LoopbackMediaServer>();
    }

    /// <summary>Gets the listener's address, starting it when it is not running yet.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>http://127.0.0.1:{port}/</c>.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the server has been disposed.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Uri> GetBaseAddressAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _baseAddress) is { } running)
        {
            return running;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_baseAddress is null)
            {
                var app = Build();
                await app.StartAsync(cancellationToken);
                _app = app;
                var bound = new Uri(app.Urls.Single());
                Volatile.Write(ref _baseAddress, new Uri($"http://{IPAddress.Loopback}:{bound.Port}/"));
                LogStarted(_logger, bound.Port);
            }

            return _baseAddress!;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Stops the listener. Leases still open stop working with it.</summary>
    /// <returns>A task that completes when the listener has stopped.</returns>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_app is not null)
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private WebApplication Build()
    {
        // Empty: no configuration sources, so nothing outside this method decides where it listens.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Listen(IPAddress.Loopback, 0);
        });

        // The host's lifetime governs this listener (it stops when the host disposes it), not signals or the console.
        builder.Services.AddSingleton<IHostLifetime, HostOwnedLifetime>();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(new ForwardingLoggerProvider(_loggerFactory));
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Logging.AddFilter("System", LogLevel.Warning);

        var app = builder.Build();
        app.Run(context => LoopbackMediaEndpoint.HandleAsync(context, _leases, _providers, _logger, app.Lifetime.ApplicationStopping));
        return app;
    }

    [LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "The loopback media listener for FFmpeg is listening on 127.0.0.1:{Port}.")]
    private static partial void LogStarted(ILogger logger, int port);

    /// <summary>A lifetime that waits for nothing and listens to no signal: the outer host starts and stops the listener.</summary>
    private sealed class HostOwnedLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>Hands the listener's log lines to the host's log.</summary>
    /// <param name="loggerFactory">The host's log.</param>
    private sealed class ForwardingLoggerProvider(ILoggerFactory loggerFactory) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => loggerFactory.CreateLogger(categoryName);

        public void Dispose()
        {
            // The host's log is the host's to dispose.
        }
    }
}
