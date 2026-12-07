// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using Stratos.Core.Plugins;

namespace Stratos.Core.Tests.Plugins;

/// <summary>A failure log that keeps what it was told, so tests can read it back.</summary>
internal sealed class RecordingExtensionFailureLog : IExtensionFailureLog
{
    private readonly ConcurrentQueue<string> _entries = new();
    private readonly ConcurrentQueue<Exception> _exceptions = new();

    /// <summary>Gets the entries in the order they arrived, as <c>failed:Timeout</c> or <c>circuit:Open</c>.</summary>
    public IReadOnlyList<string> Entries => [.. _entries];

    /// <summary>Gets the exceptions of the failed calls.</summary>
    public IReadOnlyList<Exception> Exceptions => [.. _exceptions];

    /// <inheritdoc/>
    public void CallFailed(Type extensionType, ExtensionFailureKind kind, Exception? exception)
    {
        _entries.Enqueue($"failed:{kind}");
        if (exception is not null)
        {
            _exceptions.Enqueue(exception);
        }
    }

    /// <inheritdoc/>
    public void CircuitChanged(Type extensionType, CircuitState state) => _entries.Enqueue($"circuit:{state}");
}
