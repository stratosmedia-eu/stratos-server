// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Libraries.Commands;

/// <summary>
/// Tracks the logons one library command stores, so a command that fails afterwards leaves none behind, and the
/// ones it replaced or removed are deleted only once the change is saved.
/// </summary>
/// <param name="store">The store that holds the logons.</param>
internal sealed class RootLogons(IStorageCredentialStore store)
{
    private readonly List<string> _created = [];
    private readonly List<string> _obsolete = [];

    /// <summary>Gets a value indicating whether the change that holds these logons is saved (see <see cref="MarkSaved"/>).</summary>
    public bool IsSaved { get; private set; }

    /// <summary>Marks the change as saved: from now on the new secrets stay, whatever happens after (an event that fails to publish).</summary>
    public void MarkSaved() => IsSaved = true;

    /// <summary>Decides the credential reference a requested root ends up with.</summary>
    /// <param name="requested">The root as requested.</param>
    /// <param name="root">The root as it will be saved (an existing one, or the new one).</param>
    /// <param name="existing">The reference the existing root has, or <c>null</c>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The root with its reference: the new logon's when the request has one (the old secret is deleted after the save),
    /// none when the request removes the logon (likewise), else the existing one. A local root never has a logon.
    /// </returns>
    public async Task<Result<LibraryRoot>> ApplyAsync(LibraryRootDto requested, LibraryRoot root, string? existing, CancellationToken cancellationToken)
    {
        if (requested.Logon is not null && requested.RemoveLogon == true)
        {
            return StorageErrors.CredentialsInvalid;
        }

        if (root.Kind == StorageKind.Local)
        {
            Discard(existing);
            return root with { CredentialsRef = null };
        }

        if (requested.RemoveLogon == true)
        {
            Discard(existing);
            return root with { CredentialsRef = null };
        }

        if (requested.Logon is not { } logon)
        {
            return root with { CredentialsRef = existing };
        }

        var isValid = !string.IsNullOrWhiteSpace(logon.UserName)
            && !logon.UserName.Any(char.IsControl)
            && !(logon.Domain?.Any(char.IsControl) ?? false)
            && logon.UserName.Length <= StorageCredentials.MaxLength
            && (logon.Password?.Length ?? 0) <= StorageCredentials.MaxLength
            && (logon.Domain?.Length ?? 0) <= StorageCredentials.MaxLength;
        if (!isValid)
        {
            return StorageErrors.CredentialsInvalid;
        }

        var reference = await store.SaveAsync(new StorageCredentials(logon.UserName, logon.Password ?? string.Empty, logon.Domain), cancellationToken).ConfigureAwait(false);
        _created.Add(reference);
        Discard(existing);
        return root with { CredentialsRef = reference };
    }

    /// <summary>Marks the secret of a root that is removed, to be deleted after the save.</summary>
    /// <param name="reference">The reference, or <c>null</c> for a root without a logon.</param>
    public void Discard(string? reference)
    {
        if (reference is not null)
        {
            _obsolete.Add(reference);
        }
    }

    /// <summary>Deletes the secrets the failed command stored.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are deleted.</returns>
    public async Task RollBackAsync(CancellationToken cancellationToken)
    {
        foreach (var reference in _created)
        {
            await store.DeleteAsync(reference, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Deletes the secrets that the saved change replaced or removed.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are deleted.</returns>
    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        foreach (var reference in _obsolete)
        {
            await store.DeleteAsync(reference, cancellationToken).ConfigureAwait(false);
        }
    }
}
