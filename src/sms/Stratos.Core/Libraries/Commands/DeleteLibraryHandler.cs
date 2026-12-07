// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Stratos.Core.Events;
using Stratos.Core.Results;
using Stratos.Core.Storage;

namespace Stratos.Core.Libraries.Commands;

/// <summary>Deletes a library with its roots, its items, and their watch history, for a server admin.</summary>
/// <param name="libraries">Deletes the library.</param>
/// <param name="time">The clock.</param>
/// <param name="events">Announces that the library is gone.</param>
/// <param name="credentials">Stores the logons of network shares and deletes them with their roots.</param>
/// <param name="logger">Logs a logon that could not be deleted; <c>null</c> logs nothing.</param>
public sealed partial class DeleteLibraryHandler(ILibraryRepository libraries, TimeProvider time, IEventPublisher events, IStorageCredentialStore credentials, ILogger<DeleteLibraryHandler>? logger = null)
{
    /// <summary>Deletes the library.</summary>
    /// <param name="id">The identifier of the library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="LibraryErrors.NotFound"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var library = await libraries.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (!await libraries.DeleteAsync(id, cancellationToken).ConfigureAwait(false))
        {
            return LibraryErrors.NotFound(id);
        }

        // The roots are gone, and so are their logons.
        foreach (var reference in library?.Roots.Select(root => root.CredentialsRef).OfType<string>() ?? [])
        {
            // The row is gone, so the clean-up goes on whatever the request does: it ignores the caller's token, and a file
            // that cannot be deleted does not keep the rest (or the event) back.
            try
            {
                await credentials.DeleteAsync(reference, CancellationToken.None).ConfigureAwait(false);
            }
            catch (IOException exception)
            {
                // Only the reference and the error type are logged, never the secret or the file's message.
                LogSecretNotDeleted(logger ?? NullLogger<DeleteLibraryHandler>.Instance, reference, exception.GetType().Name);
            }
        }

        await events.PublishAsync(new LibraryChanged(id, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The logon {Reference} of a deleted library root could not be deleted ({ErrorType}); the file stays in the data folder.")]
    private static partial void LogSecretNotDeleted(ILogger logger, string reference, string errorType);
}
