// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Storage.Smb;

/// <summary>The limits and timeouts of the <see cref="SmbStorageProvider"/>. The defaults follow spike NSRC-01.</summary>
public sealed record SmbStorageOptions
{
    /// <summary>Gets how long the provider waits for a server to accept a TCP connection.</summary>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets how long the provider waits for the answer to one request. Long enough for a NAS that has to
    /// wake its disks first.
    /// </summary>
    public TimeSpan ResponseTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets how long an unused connection stays open for the next operation.</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Gets how many unused connections are kept per share.</summary>
    public int MaxIdleConnectionsPerShare { get; init; } = 4;

    /// <summary>
    /// Gets how many connections to one share may be in use at once: operations in flight plus open
    /// streams. Further operations wait.
    /// </summary>
    public int MaxConnectionsPerShare { get; init; } = 32;

    /// <summary>
    /// Gets how long an operation waits for one of the <see cref="MaxConnectionsPerShare"/> connections to come free
    /// before it fails as offline, so that a full share answers 503 instead of keeping a player waiting (GAPS #87).
    /// </summary>
    public TimeSpan SlotWaitTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets how long the provider leaves a share alone after the first failed connection attempt.</summary>
    public TimeSpan InitialBackoff { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Gets the longest pause between two connection attempts. The pause doubles with every failure up to this value.</summary>
    public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Gets the smallest number of bytes a stream asks the server for, so that many small reads do not
    /// become many requests. Below 85 000 bytes, which keeps the buffers off the large object heap.
    /// </summary>
    public int MinReadSize { get; init; } = 64 * 1024;

    /// <summary>
    /// Gets how long the watcher leaves an unanswered change notification pending before canceling it and sending
    /// it again, so a connection that died silently is detected. The default is 5 minutes.
    /// </summary>
    public TimeSpan WatchRenewalInterval { get; init; } = TimeSpan.FromMinutes(5);
}
