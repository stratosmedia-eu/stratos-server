// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Libraries;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Collections;

/// <summary>Runs <see cref="AutomaticCollectionService"/> for a library when its scan has completed, metadata and artwork phases included (COLL-02).</summary>
/// <param name="libraries">Loads the library.</param>
/// <param name="service">Updates the automatic collections.</param>
public sealed class AutomaticCollectionSubscriber(ILibraryRepository libraries, AutomaticCollectionService service) : IEventSubscriber<LibraryScanProgressed>
{
    /// <inheritdoc/>
    public async Task HandleAsync(LibraryScanProgressed domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.Phase == ScanPhase.Completed && await libraries.GetByIdAsync(domainEvent.LibraryId, cancellationToken).ConfigureAwait(false) is { } library)
        {
            await service.ReconcileAsync(library, cancellationToken).ConfigureAwait(false);
        }
    }
}
