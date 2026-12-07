// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Plugins;

namespace Stratos.MediaServer.Plugins;

/// <summary>Writes extension failures and quarantine changes to the server log.</summary>
/// <param name="logger">The logger to write to.</param>
internal sealed partial class LoggerExtensionFailureLog(ILogger<SafeExtensionInvoker> logger) : IExtensionFailureLog
{
    /// <inheritdoc/>
    public void CallFailed(Type extensionType, ExtensionFailureKind kind, Exception? exception)
    {
        ArgumentNullException.ThrowIfNull(extensionType);

        LogCallFailed(logger, exception, TypeName(extensionType), kind);
    }

    /// <inheritdoc/>
    public void CircuitChanged(Type extensionType, CircuitState state)
    {
        ArgumentNullException.ThrowIfNull(extensionType);

        LogCircuitChanged(logger, TypeName(extensionType), state);
    }

    private static string TypeName(Type type) => type.FullName ?? type.Name;

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Plugin extension {Extension} failed ({Kind}).")]
    private static partial void LogCallFailed(ILogger logger, Exception? exception, string extension, ExtensionFailureKind kind);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Circuit of plugin extension {Extension} is now {State}.")]
    private static partial void LogCircuitChanged(ILogger logger, string extension, CircuitState state);
}
