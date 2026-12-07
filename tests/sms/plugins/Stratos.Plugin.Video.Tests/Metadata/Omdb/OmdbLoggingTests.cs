// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Net;
using Stratos.Plugin.Video.Metadata.Omdb;

namespace Stratos.Plugin.Video.Tests.Metadata.Omdb;

/// <summary>Tests that the OMDb key never reaches a log line (security.md, the H7117 follow-up).</summary>
public sealed class OmdbLoggingTests
{
    private const string Key = "LOG-SECRET-KEY-789";

    /// <summary>Verifies that a lookup with a key writes no log line that carries the key or the apikey parameter.</summary>
    [Fact]
    public async Task LookupAsync_WithKey_NoLogLineCarriesTheKey()
    {
        // Arrange: a loopback address, which the outbound guard refuses before any connection; the request is still logged.
        var captured = new CapturingLoggerProvider();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Omdb:BaseUrl"] = "https://127.0.0.1/" }).Build();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(captured));
        services.AddSingleton<IProviderKeyStore>(new FixedKeys(Key));
        services.AddOmdbRatings(configuration);
        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<OmdbClient>();

        // Act
        var result = await client.LookupAsync("tt0111161", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse("the loopback address is refused");
        captured.Messages.Should().NotContain(message => message.Contains(Key, StringComparison.Ordinal));
        captured.Messages.Should().NotContain(message => message.Contains("apikey", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class FixedKeys(string key) : IProviderKeyStore
    {
        public bool Contains(string providerId) => providerId == OmdbClient.ProviderId;

        public Task<string?> FindAsync(string providerId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(providerId == OmdbClient.ProviderId ? key : null);

        public Task SaveAsync(string providerId, string apiKey, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> DeleteAsync(string providerId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_messages)
                {
                    return [.. _messages];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new Capture(this);

        public void Dispose()
        {
        }

        private void Add(string message)
        {
            lock (_messages)
            {
                _messages.Add(message);
            }
        }

        private sealed class Capture(CapturingLoggerProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                owner.Add(formatter(state, exception));
            }
        }
    }
}
