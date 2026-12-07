// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ids;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Storage.Commands;

/// <summary>
/// Checks whether the server can read a location, before it is saved as a library root: the address is
/// well-formed, the storage answers, and the credentials (or guest access) are accepted.
/// </summary>
/// <param name="providers">The storage providers, one per kind of root.</param>
/// <param name="ids">The generator for the identifier a root needs to be checked.</param>
/// <remarks>
/// Nothing is stored. The credentials of the request are used for this one check and are neither logged
/// nor returned; the answer only says whether there were any.
/// </remarks>
public sealed class TestStorageHandler(IEnumerable<IStorageProvider> providers, IIdGenerator ids)
{
    /// <summary>Tries to list the location.</summary>
    /// <param name="request">The kind, the location, and optional credentials.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The outcome of the check: reachable or not, with the reason. A request that is not well-formed is an
    /// error instead: <see cref="LibraryErrors.RootLocationInvalid"/>,
    /// <see cref="LibraryErrors.RootLocationHasCredentials"/>, or <see cref="StorageErrors.CredentialsInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the kind of the request is not a defined value.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<StorageTestResponse>> HandleAsync(StorageTestRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The same form rules a saved root has to pass.
        var libraryRoot = LibraryRoot.Create(ids.NewId(), request.Kind, request.Location);
        if (libraryRoot.IsFailure)
        {
            return libraryRoot.Error;
        }

        var credentials = ReadCredentials(request);
        if (credentials.IsFailure)
        {
            return credentials.Error;
        }

        var provider = providers.FirstOrDefault(provider => provider.Kind == request.Kind)
            ?? throw new InvalidOperationException($"No storage provider is registered for roots of kind '{request.Kind}'.");
        var hasCredentials = credentials.Value.Credentials is not null;
        var listing = await provider
            .ListAsync(StorageRoot.From(libraryRoot.Value, credentials.Value.Credentials), StoragePath.Root, cancellationToken)
            .ConfigureAwait(false);

        return listing.IsSuccess
            ? new StorageTestResponse(Reachable: true, hasCredentials, EntryCount: listing.Value.Count)
            : new StorageTestResponse(Reachable: false, hasCredentials, ErrorCode: listing.Error.Code, Message: listing.Error.Message);
    }

    private static Result<OptionalCredentials> ReadCredentials(StorageTestRequest request)
    {
        // Local folders have no logon; credentials sent along with one are not used.
        if (request.Kind == StorageKind.Local || (string.IsNullOrEmpty(request.UserName) && string.IsNullOrEmpty(request.Password)))
        {
            return new OptionalCredentials(null);
        }

        var isValid = !string.IsNullOrWhiteSpace(request.UserName)
            && !request.UserName.Any(char.IsControl)
            && !(request.Domain?.Any(char.IsControl) ?? false)
            && request.UserName.Length <= StorageCredentials.MaxLength
            && (request.Password?.Length ?? 0) <= StorageCredentials.MaxLength
            && (request.Domain?.Length ?? 0) <= StorageCredentials.MaxLength;
        return isValid
            ? new OptionalCredentials(new StorageCredentials(request.UserName!, request.Password ?? string.Empty, request.Domain))
            : StorageErrors.CredentialsInvalid;
    }

    /// <summary>Credentials or none; a <see cref="Result{T}"/> cannot carry <c>null</c>.</summary>
    private sealed record OptionalCredentials(StorageCredentials? Credentials);
}
