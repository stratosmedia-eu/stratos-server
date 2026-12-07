// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Plugins;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Tests that the host wires the safe extension invoker to the server log.</summary>
public sealed class LoggerExtensionFailureLogTests
{
    /// <summary>Verifies that the host provides the invoker and the quarantine view, and that they are one object.</summary>
    [Fact]
    public async Task Build_ExtensionInvoker_IsAvailableAsOneSingleton()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var app = host.Build();

        // Act
        var invoker = app.Services.GetRequiredService<IExtensionInvoker>();

        // Assert
        app.Services.GetRequiredService<IExtensionQuarantine>().Should().BeSameAs(invoker);
    }

    /// <summary>Verifies that failures and circuit changes are written as warnings with the exception attached.</summary>
    [Fact]
    public async Task ExtensionFailureLog_FailureAndCircuitChange_AreLoggedAsWarnings()
    {
        // Arrange
        using var host = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs);
        await using var app = host.Build();
        var log = app.Services.GetRequiredService<IExtensionFailureLog>();
        var boom = new InvalidOperationException("boom");

        // Act
        log.CallFailed(typeof(LoggerExtensionFailureLogTests), ExtensionFailureKind.Exception, boom);
        log.CircuitChanged(typeof(LoggerExtensionFailureLogTests), CircuitState.Open);

        // Assert
        var entries = logs.Entries.Where(entry => entry.Category == typeof(SafeExtensionInvoker).FullName).ToArray();
        entries.Should().HaveCount(2).And.OnlyContain(entry => entry.Level == LogLevel.Warning);
        entries[0].Message.Should().Contain(nameof(LoggerExtensionFailureLogTests)).And.Contain("Exception");
        entries[0].Exception.Should().BeSameAs(boom);
        entries[1].Message.Should().Contain("Open");
    }
}
