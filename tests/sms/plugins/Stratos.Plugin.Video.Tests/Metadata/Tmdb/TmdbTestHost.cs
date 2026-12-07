// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Metadata;
using Stratos.Core.Plugins;
using Stratos.Plugin.Abstractions.Extensions;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Video;
using Stratos.Plugin.Video.Metadata.Tmdb;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>A clock the test moves by hand. Only the time of day is controlled; timers run on the real clock.</summary>
internal sealed class ManualClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>The real provider, wired as the Video plugin wires it, on top of <see cref="FakeTmdbHandler"/>.</summary>
internal sealed class TmdbTestHost : IDisposable
{
    /// <summary>A made-up token; it belongs to no account.</summary>
    public const string FakeKey = "fake-read-token-not-a-real-key";

    private readonly ServiceProvider _services;
    private readonly IServiceScope _scope;
    private readonly ConcurrentQueue<string> _log = new();

    private TmdbTestHost(FakeTmdbHandler handler, ManualClock clock, ServiceProvider services)
    {
        _log = services.GetRequiredService<ConcurrentQueue<string>>();
        Handler = handler;
        Clock = clock;
        _services = services;
        _scope = services.CreateScope();
        Provider = _scope.ServiceProvider.GetServices<IMetadataProvider>().OfType<TmdbMetadataProvider>().Single();
    }

    public FakeTmdbHandler Handler { get; }

    /// <summary>Gets everything that was logged (messages and exceptions), for checking that the key never appears.</summary>
    public string LogText => string.Join('\n', _log);

    public ManualClock Clock { get; }

    public TmdbMetadataProvider Provider { get; }

    public VideoMetadataEnrichment Enrichment => _scope.ServiceProvider.GetRequiredService<VideoMetadataEnrichment>();

    public TmdbClient Client => _services.GetRequiredService<TmdbClient>();

    /// <summary>Builds a host.</summary>
    /// <param name="settings">Settings that replace the defaults (<c>Tmdb:</c> prefix is added). A <c>null</c> value removes the setting.</param>
    /// <param name="store">Where the answers are kept across hosts (a restart); <c>null</c> for memory only.</param>
    /// <param name="enrichers">The enrichers other plugins would add.</param>
    /// <returns>The host.</returns>
    public static TmdbTestHost Create(IReadOnlyDictionary<string, string?>? settings = null, IProviderResponseStore? store = null, params IVideoMetadataEnricher[] enrichers)
    {
        var values = new Dictionary<string, string?>
        {
            ["Tmdb:ApiKey"] = FakeKey,
            ["Tmdb:BaseUrl"] = "https://tmdb.test/3/",
            ["Tmdb:RetryBaseDelay"] = "00:00:00.001",
            ["Tmdb:RequestsPerSecond"] = "1000",
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            values[$"Tmdb:{key}"] = value;
        }

        var handler = new FakeTmdbHandler();
        var clock = new ManualClock();
        var services = new ServiceCollection();
        var log = new ConcurrentQueue<string>();
        services.AddSingleton(log);
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(new CapturingLoggerProvider(log)));
        services.AddSingleton<TimeProvider>(clock);
        if (store is not null)
        {
            services.AddSingleton(store);
        }

        services.AddSingleton<IExtensionProvider<IVideoMetadataEnricher>>(new ExtensionProvider<IVideoMetadataEnricher>(enrichers));
        services.AddSingleton<IExtensionInvoker>(new SafeExtensionInvoker(new ExtensionInvokerOptions(), TimeProvider.System, new SilentFailureLog()));
        services.AddTmdbMetadata(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddHttpClient(TmdbClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        return new TmdbTestHost(handler, clock, services.BuildServiceProvider());
    }

    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
    }

    private sealed class CapturingLoggerProvider(ConcurrentQueue<string> log) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(log);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger(ConcurrentQueue<string> log) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            log.Enqueue($"{logLevel}: {formatter(state, exception)} {exception}");
    }

    private sealed class SilentFailureLog : IExtensionFailureLog
    {
        public void CallFailed(Type extensionType, ExtensionFailureKind kind, Exception? exception)
        {
        }

        public void CircuitChanged(Type extensionType, CircuitState state)
        {
        }
    }
}
