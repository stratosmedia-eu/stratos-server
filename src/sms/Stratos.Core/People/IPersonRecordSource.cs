// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.People;

/// <summary>Fetches a person's record from a metadata source (VID-08.2c); the Video plugin's TMDb source implements it.</summary>
public interface IPersonRecordSource
{
    /// <summary>Fetches the record of a person from the source they are known by.</summary>
    /// <param name="current">The record as stored; its <c>tmdb</c> identifier names the person at the source.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The fetched record with the same id, or an error when the source cannot say.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<PersonRecord>> FetchAsync(PersonRecord current, CancellationToken cancellationToken = default);
}
