// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Plugin.Abstractions.Scanning;

/// <summary>
/// The domain provider's part in discovering a library: it tells the scan which entries of a root belong
/// to its media type.
/// </summary>
/// <remarks>
/// <para>
/// The server walks the library roots itself, through its storage providers, and asks the scanner about
/// every entry it meets. The scanner prunes (system folders, extras, samples, files of another type) and
/// picks the candidates; what a candidate <i>is</i> is the <see cref="IItemResolver"/>'s question, asked
/// only for entries that are new or changed.
/// </para>
/// <para>
/// One scanner is active per media type. Implementations are registered by a domain provider plugin and
/// must be safe to call from several threads at once.
/// </para>
/// </remarks>
public interface IMediaScanner
{
    /// <summary>Gets the media type whose libraries this scanner serves.</summary>
    MediaType MediaType { get; }

    /// <summary>Decides what the scan does with one entry.</summary>
    /// <param name="entry">The file or folder the scan found.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Whether the entry is skipped, entered, or handed to the resolver.</returns>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="cancellationToken"/> is canceled.
    /// </exception>
    ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default);
}
