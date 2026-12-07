// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Stratos.Core.Results;
using Stratos.Core.Storage;

namespace Stratos.Storage.Smb;

/// <summary>
/// The connections of the <see cref="SmbStorageProvider"/>, grouped per share and logon. A connection is
/// rented for one operation, or for the lifetime of one stream, and has one user at a time.
/// </summary>
/// <remarks>
/// <para>
/// <b>Backoff.</b> When a share cannot be reached, or refuses the logon, the pool leaves it alone for a
/// while and answers with the same error at once: 2 s after the first failure, doubling up to 60 s. A scan
/// of a library on a NAS that is switched off therefore costs one connection attempt, not one per file,
/// and a wrong password is not tried over and over until the account is locked.
/// </para>
/// <para>Unused connections are closed after <see cref="SmbStorageOptions.IdleTimeout"/>.</para>
/// </remarks>
internal sealed partial class SmbConnectionPool : IDisposable
{
    private readonly ConcurrentDictionary<SmbShareKey, Share> _shares = new();
    private readonly SmbStorageOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly ITimer _cleanup;
    private volatile bool _disposed;

    /// <summary>Creates an empty pool.</summary>
    /// <param name="options">The limits and timeouts.</param>
    /// <param name="time">The clock for idle times and backoff.</param>
    /// <param name="logger">Where a full share is reported (GAPS #87); <c>null</c> for none.</param>
    public SmbConnectionPool(SmbStorageOptions options, TimeProvider time, ILogger? logger = null)
    {
        _options = options;
        _time = time;
        _logger = logger ?? NullLogger.Instance;
        _cleanup = time.CreateTimer(_ => CloseIdleConnections(), null, options.IdleTimeout, options.IdleTimeout);
    }

    /// <summary>Takes an unused connection to a share, or opens one.</summary>
    /// <param name="key">The share and the logon.</param>
    /// <param name="forceNew"><c>true</c> to open a new connection even when an unused one exists.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The connection, to be given back with <see cref="Return"/>. Otherwise
    /// <see cref="StorageErrors.Offline(string)"/> or <see cref="StorageErrors.CredentialsRejected"/>.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<SmbConnection>> RentAsync(SmbShareKey key, bool forceNew, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var share = _shares.GetOrAdd(key, _ => new Share(_options.MaxConnectionsPerShare));

        if (!await share.Slots.WaitAsync(_options.SlotWaitTimeout, cancellationToken).ConfigureAwait(false))
        {
            LogPoolFull(_logger, key.Host, key.Port, key.Share, _options.MaxConnectionsPerShare, _options.SlotWaitTimeout.TotalSeconds);
            return StorageErrors.Offline("Every connection to the share is in use.");
        }

        var rented = false;
        try
        {
            if (!forceNew && share.TakeIdle(_time.GetTimestamp(), _time, _options.IdleTimeout) is { } idle)
            {
                rented = true;
                return idle;
            }

            if (share.GetBackoffError(_time) is { } error)
            {
                return error;
            }

            var opened = await OpenAsync(key, cancellationToken).ConfigureAwait(false);
            if (opened.IsFailure)
            {
                share.RecordFailure(opened.Error, _time, _options);
                return opened;
            }

            share.RecordSuccess();
            rented = true;
            return opened;
        }
        finally
        {
            if (!rented)
            {
                share.Slots.Release();
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Every connection to the SMB share {Host}:{Port}/{Share} is in use ({Max} at most); the request gives up after {WaitSeconds} s. A reader that never gave its connection back would show here.")]
    private static partial void LogPoolFull(ILogger logger, string host, int port, string share, int max, double waitSeconds);

    /// <summary>Gives a rented connection back. A broken one is closed, a healthy one is kept for the next operation.</summary>
    /// <param name="connection">A connection from <see cref="RentAsync"/>.</param>
    public void Return(SmbConnection connection)
    {
        if (!_shares.TryGetValue(connection.Key, out var share))
        {
            connection.Dispose();
            return;
        }

        if (_disposed || connection.IsBroken || !share.AddIdle(connection, _time.GetTimestamp(), _options.MaxIdleConnectionsPerShare))
        {
            connection.Dispose();
        }

        share.Slots.Release();
    }

    /// <summary>Closes the unused connections. Connections that are rented are closed when they come back.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cleanup.Dispose();
        foreach (var share in _shares.Values)
        {
            share.CloseIdle(_ => true);
        }
    }

    private void CloseIdleConnections()
    {
        var now = _time.GetTimestamp();
        foreach (var share in _shares.Values)
        {
            share.CloseIdle(connection => _time.GetElapsedTime(connection.IdleSince, now) >= _options.IdleTimeout);
        }
    }

    private async Task<Result<SmbConnection>> OpenAsync(SmbShareKey key, CancellationToken cancellationToken)
    {
        IPAddress[] addresses;
        if (IPAddress.TryParse(key.Host, out var literal))
        {
            addresses = [literal];
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(key.Host, cancellationToken).ConfigureAwait(false);
            }
            catch (SocketException)
            {
                return StorageErrors.Offline("The name of the server cannot be resolved.");
            }
        }

        // The SMB client's own connect has no timeout (135 s for a dead address in the spike), so reachability is checked here.
        IPAddress? reachable = null;
        foreach (var address in addresses.OrderBy(address => address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Take(4))
        {
            if (await CanConnectAsync(address, key.Port, cancellationToken).ConfigureAwait(false))
            {
                reachable = address;
                break;
            }
        }

        if (reachable is null)
        {
            return StorageErrors.Offline($"The server does not answer on port {key.Port}.");
        }

        // Not canceled half-way: a connection that nobody waits for would never be closed.
        var opened = await Task.Run(() => SmbConnection.Open(reachable, key, _options), CancellationToken.None).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested && opened.IsSuccess)
        {
            opened.Value.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }

        return opened;
    }

    private async Task<bool> CanConnectAsync(IPAddress address, int port, CancellationToken cancellationToken)
    {
        using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.ConnectTimeout);
        try
        {
            await socket.ConnectAsync(new IPEndPoint(address, port), timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>The connections and the backoff state of one share and logon.</summary>
    private sealed class Share(int maxConnections)
    {
        private readonly Lock _lock = new();
        private readonly Stack<SmbConnection> _idle = new();
        private Error? _lastError;
        private int _failures;
        private long _failedAt;
        private TimeSpan _backoff;

        /// <summary>Gets the limit on connections in use.</summary>
        public SemaphoreSlim Slots { get; } = new(maxConnections, maxConnections);

        /// <summary>Takes the most recently used idle connection that has not been idle for too long.</summary>
        public SmbConnection? TakeIdle(long now, TimeProvider time, TimeSpan idleTimeout)
        {
            lock (_lock)
            {
                while (_idle.TryPop(out var connection))
                {
                    if (time.GetElapsedTime(connection.IdleSince, now) < idleTimeout)
                    {
                        return connection;
                    }

                    connection.Dispose();
                }

                return null;
            }
        }

        /// <summary>Keeps a connection for later, unless enough are kept already.</summary>
        public bool AddIdle(SmbConnection connection, long now, int maxIdle)
        {
            lock (_lock)
            {
                if (_idle.Count >= maxIdle)
                {
                    return false;
                }

                connection.IsNew = false;
                connection.IdleSince = now;
                _idle.Push(connection);
                return true;
            }
        }

        /// <summary>Closes the idle connections a rule selects.</summary>
        public void CloseIdle(Func<SmbConnection, bool> shouldClose)
        {
            lock (_lock)
            {
                var kept = _idle.Where(connection => !shouldClose(connection)).Reverse().ToArray();
                foreach (var connection in _idle.Where(shouldClose))
                {
                    connection.Dispose();
                }

                _idle.Clear();
                foreach (var connection in kept)
                {
                    _idle.Push(connection);
                }
            }
        }

        /// <summary>Gets the error of the last failed attempt while its pause lasts.</summary>
        public Error? GetBackoffError(TimeProvider time)
        {
            lock (_lock)
            {
                return _lastError is not null && time.GetElapsedTime(_failedAt) < _backoff ? _lastError : null;
            }
        }

        public void RecordFailure(Error error, TimeProvider time, SmbStorageOptions options)
        {
            lock (_lock)
            {
                _failures++;
                _lastError = error;
                _failedAt = time.GetTimestamp();
                var factor = Math.Pow(2, Math.Min(_failures - 1, 16));
                _backoff = TimeSpan.FromTicks((long)Math.Min(options.InitialBackoff.Ticks * factor, options.MaxBackoff.Ticks));
            }
        }

        public void RecordSuccess()
        {
            lock (_lock)
            {
                _failures = 0;
                _lastError = null;
            }
        }
    }
}
