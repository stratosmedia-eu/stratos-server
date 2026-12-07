// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Stratos.Core.Storage;

namespace Stratos.MediaServer.MediaInputs;

/// <summary>
/// The open leases of the loopback media endpoint (NSRC-04): which token may read which file of which root, and until
/// when.
/// </summary>
/// <remarks>
/// A lease is found by its ID, which is in the URL's path and is no secret; the token in the query is compared in
/// constant time. Both are random. A lease ends when the job disposes it, or when its lifetime is over; expired leases
/// are dropped when they are asked for and whenever a new lease is issued.
/// </remarks>
/// <param name="timeProvider">The clock for lifetimes.</param>
internal sealed class LoopbackMediaLeases(TimeProvider timeProvider)
{
    /// <summary>The random bytes of a token: 256 bits.</summary>
    internal const int TokenBytes = 32;

    private const int IdBytes = 12;

    private readonly ConcurrentDictionary<string, Lease> _leases = new(StringComparer.Ordinal);

    /// <summary>Gets the number of leases that are open (expired ones may still be counted until the next sweep).</summary>
    public int Count => _leases.Count;

    /// <summary>Issues a lease for one file.</summary>
    /// <param name="root">The root the file is on.</param>
    /// <param name="path">The file, relative to the root.</param>
    /// <param name="lifetime">How long the lease lasts at most.</param>
    /// <returns>The lease. Its token is handed out once, in the URL.</returns>
    public Lease Issue(StorageRoot root, string path, TimeSpan lifetime)
    {
        Sweep();
        var lease = new Lease(
            Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(IdBytes)),
            Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes)),
            root,
            path,
            timeProvider.GetUtcNow() + lifetime);
        _leases[lease.Id] = lease;
        return lease;
    }

    /// <summary>Finds the lease with an ID when the token matches it and it has not expired.</summary>
    /// <param name="id">The lease ID from the URL.</param>
    /// <param name="token">The token from the URL, or <c>null</c> when there was none.</param>
    /// <returns>The lease, or <c>null</c> when there is no such lease, the token is wrong, or the lease has expired.</returns>
    public Lease? Find(string id, string? token)
    {
        if (token is null || !_leases.TryGetValue(id, out var lease))
        {
            return null;
        }

        if (lease.ExpiresAt <= timeProvider.GetUtcNow())
        {
            Revoke(lease);
            return null;
        }

        // Fixed time: a wrong token says nothing about how much of it was right. Different lengths are refused
        // without looking at the contents.
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token), lease.TokenBytesAscii) ? lease : null;
    }

    /// <summary>Ends a lease: its URL stops working, and requests still being served are aborted.</summary>
    /// <param name="lease">The lease.</param>
    public void Revoke(Lease lease)
    {
        if (_leases.TryRemove(new KeyValuePair<string, Lease>(lease.Id, lease)))
        {
            lease.Dispose();
        }
    }

    private void Sweep()
    {
        var now = timeProvider.GetUtcNow();
        foreach (var lease in _leases.Values)
        {
            if (lease.ExpiresAt <= now)
            {
                Revoke(lease);
            }
        }
    }

    /// <summary>One lease: a token bound to one file of one root.</summary>
    internal sealed class Lease : IDisposable
    {
        private readonly CancellationTokenSource _ended = new();

        /// <summary>Initializes a new instance of the <see cref="Lease"/> class.</summary>
        /// <param name="id">The lease ID (URL path, not secret).</param>
        /// <param name="token">The token (URL query, secret).</param>
        /// <param name="root">The root the file is on.</param>
        /// <param name="path">The file, relative to the root.</param>
        /// <param name="expiresAt">When the lease ends at the latest.</param>
        public Lease(string id, string token, StorageRoot root, string path, DateTimeOffset expiresAt)
        {
            Id = id;
            Token = token;
            TokenBytesAscii = Encoding.ASCII.GetBytes(token);
            Root = root;
            Path = path;
            ExpiresAt = expiresAt;
            Ended = _ended.Token;
        }

        /// <summary>Gets the lease ID.</summary>
        public string Id { get; }

        /// <summary>Gets the token. Never logged.</summary>
        public string Token { get; }

        /// <summary>Gets the root the file is on.</summary>
        public StorageRoot Root { get; }

        /// <summary>Gets the file, relative to the root.</summary>
        public string Path { get; }

        /// <summary>Gets when the lease ends at the latest.</summary>
        public DateTimeOffset ExpiresAt { get; }

        /// <summary>Gets a token that is canceled when the lease ends.</summary>
        /// <remarks>Kept apart from its source, so a request that found the lease just before it ended can still register.</remarks>
        public CancellationToken Ended { get; }

        /// <summary>Gets the token as ASCII bytes, for the comparison.</summary>
        internal byte[] TokenBytesAscii { get; }

        /// <summary>Marks the lease as ended. Only <see cref="Revoke"/> calls it.</summary>
        public void Dispose()
        {
            _ended.Cancel();
            _ended.Dispose();
        }

        /// <inheritdoc/>
        public override string ToString() => $"Lease {Id}";
    }
}
