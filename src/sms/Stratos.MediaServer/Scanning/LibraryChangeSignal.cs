// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;

namespace Stratos.MediaServer.Scanning;

/// <summary>
/// Tells <see cref="LibraryWatchService"/> that a library was created, changed, or deleted, so that it reads the libraries
/// again at its next tick instead of at the next refresh.
/// </summary>
internal sealed class LibraryChangeSignal
{
    private int _requested;

    /// <summary>Records that the libraries must be read again.</summary>
    public void Request() => Volatile.Write(ref _requested, 1);

    /// <summary>Takes the request, if there is one.</summary>
    /// <returns><c>true</c> when a request was made since the last call.</returns>
    public bool TryTake() => Interlocked.Exchange(ref _requested, 0) == 1;
}

/// <summary>Raises the <see cref="LibraryChangeSignal"/> when a <see cref="LibraryChanged"/> event is published.</summary>
/// <param name="signal">The signal the watch service reads.</param>
internal sealed class LibraryChangeSubscriber(LibraryChangeSignal signal) : IEventSubscriber<LibraryChanged>
{
    /// <inheritdoc/>
    public Task HandleAsync(LibraryChanged domainEvent, CancellationToken cancellationToken = default)
    {
        signal.Request();
        return Task.CompletedTask;
    }
}
