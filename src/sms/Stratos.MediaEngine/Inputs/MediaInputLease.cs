// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Inputs;

/// <summary>
/// A <see cref="MediaInput"/> that one job may read until the lease is disposed (NSRC-04). For a loopback URL,
/// disposing revokes the URL's token, so the URL is worthless once the job is over.
/// </summary>
/// <remarks>Dispose it when the job ends, also when it fails or is canceled. Disposing twice does nothing.</remarks>
public sealed class MediaInputLease : IDisposable
{
    private Action? _revoke;

    /// <summary>Initializes a new instance of the <see cref="MediaInputLease"/> class.</summary>
    /// <param name="input">The input the job reads.</param>
    /// <param name="revoke">What ends the lease (revokes a token), or <c>null</c> when nothing needs to (a local file).</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="input"/> is <c>null</c>.</exception>
    public MediaInputLease(MediaInput input, Action? revoke = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        Input = input;
        _revoke = revoke;
    }

    /// <summary>Gets the input the job reads.</summary>
    public MediaInput Input { get; }

    /// <summary>Ends the lease.</summary>
    public void Dispose() => Interlocked.Exchange(ref _revoke, null)?.Invoke();
}
