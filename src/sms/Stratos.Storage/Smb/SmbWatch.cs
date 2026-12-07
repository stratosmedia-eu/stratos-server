// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SMBLibrary;
using Stratos.Core.Storage;

namespace Stratos.Storage.Smb;

/// <summary>
/// One running watch of <see cref="SmbStorageWatcher"/>: a background loop that connects, keeps a change notification
/// pending on the root folder, reports what arrives, and connects again when the connection ends.
/// </summary>
internal sealed class SmbWatch : IDisposable
{
    private static readonly TimeSpan _firstPause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _longestPause = TimeSpan.FromMinutes(5);

    // A request that nobody answers for this long is canceled and sent again: a connection that died silently (the NAS
    // was switched off) fails the new request, which ends the connection and starts the reconnect.
    public static readonly TimeSpan DefaultRenewAfter = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _cancelGrace = TimeSpan.FromSeconds(30);

    private readonly SmbConnectionPool _pool;
    private readonly SmbShareKey _key;
    private readonly string _basePath;
    private readonly Action<StorageChange> _onChange;
    private readonly TimeSpan _renewAfter;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    // Set by the loop when a renewal gave up on the server's answer to its cancel; only the loop reads it, after Listen.
    private bool _renewalGaveUp;

    public SmbWatch(SmbConnectionPool pool, SmbShareKey key, string basePath, Action<StorageChange> onChange, TimeSpan? renewAfter = null)
    {
        _pool = pool;
        _key = key;
        _basePath = basePath;
        _onChange = onChange;
        _renewAfter = renewAfter is { } specified && specified > TimeSpan.Zero ? specified : DefaultRenewAfter;
        _loop = Task.Run(() => RunAsync(_stop.Token));
    }

    internal TimeSpan RenewAfter => _renewAfter;

    /// <summary>Stops the watch. Nothing is reported afterwards.</summary>
    public void Dispose()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        _stop.Cancel();
        try
        {
            _loop.Wait(TimeSpan.FromSeconds(10));
        }
        catch (AggregateException)
        {
            // The loop only ends by cancellation; nothing else is left to report.
        }

        _stop.Dispose();
    }

    private async Task RunAsync(CancellationToken stop)
    {
        var pause = _firstPause;
        var wasConnected = false;
        // Whether changes may have happened since the last request was accepted: a connection ended by a failure, or a
        // failed attempt to connect again. A renewal that ends the connection on purpose leaves nothing missed.
        var missed = false;
        while (!stop.IsCancellationRequested)
        {
            var rented = await _pool.RentAsync(_key, forceNew: true, stop).ConfigureAwait(false);
            if (rented.IsSuccess)
            {
                var connection = rented.Value;
                try
                {
                    var reached = await Task.Run(() => Listen(connection, wasConnected && missed, stop), CancellationToken.None).ConfigureAwait(false);
                    wasConnected = true;
                    missed = !_renewalGaveUp;
                    pause = reached ? _firstPause : Double(pause);
                }
                finally
                {
                    // A watch connection may still have a change request outstanding (a cancel the server did not
                    // answer), which holds SMB2 credits: it is closed, never handed to a reader (GAPS #87).
                    connection.Abandon();
                    _pool.Return(connection);
                }
            }
            else
            {
                missed |= wasConnected;
                pause = Double(pause);
            }

            try
            {
                await Task.Delay(pause, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static TimeSpan Double(TimeSpan pause) => pause * 2 > _longestPause ? _longestPause : pause * 2;

    /// <summary>Keeps a notification pending until the watch stops or the connection ends.</summary>
    /// <returns><c>true</c> when at least one notification request was accepted by the server.</returns>
    private bool Listen(SmbConnection connection, bool reconnected, CancellationToken stop)
    {
        var accepted = false;
        object? handle = null;
        _renewalGaveUp = false;
        try
        {
            if (connection.OpenHandle(_basePath, AccessMask.GENERIC_READ, CreateOptions.FILE_DIRECTORY_FILE, out handle) != NTStatus.STATUS_SUCCESS)
            {
                return false;
            }

            if (reconnected && !stop.IsCancellationRequested)
            {
                // Whatever changed while there was no connection is unknown.
                _onChange(StorageChange.LostTrack);
            }

            while (!stop.IsCancellationRequested)
            {
                using var answered = new ManualResetEventSlim();
                NTStatus answer = NTStatus.STATUS_PENDING;
                byte[]? buffer = null;
                var status = connection.NotifyChange(handle!, (completed, data, _) =>
                {
                    answer = completed;
                    buffer = data;
                    answered.Set();
                }, out var request);
                if (status == NTStatus.STATUS_NOTIFY_ENUM_DIR)
                {
                    _onChange(StorageChange.LostTrack);
                    continue;
                }

                if (status != NTStatus.STATUS_PENDING || request is null)
                {
                    // The server does not support notifications here; the scheduled scan covers the root.
                    return accepted;
                }

                accepted = true;
                using (stop.Register(() => connection.CancelNotify(request)))
                {
                    if (!answered.Wait(_renewAfter, CancellationToken.None))
                    {
                        connection.CancelNotify(request);
                        if (!answered.Wait(_cancelGrace, CancellationToken.None))
                        {
                            // The connection is closed by the loop (GAPS #87); this renewal is not a lost connection.
                            _renewalGaveUp = true;
                            return accepted;
                        }
                    }
                }

                if (stop.IsCancellationRequested || connection.IsBroken)
                {
                    return accepted;
                }

                switch (answer)
                {
                    case NTStatus.STATUS_SUCCESS:
                        foreach (var change in SmbStorageWatcher.ToChanges(buffer))
                        {
                            _onChange(change);
                        }

                        break;
                    case NTStatus.STATUS_NOTIFY_ENUM_DIR:
                        _onChange(StorageChange.LostTrack);
                        break;
                    case NTStatus.STATUS_CANCELLED:
                        break;
                    default:
                        return accepted;
                }
            }

            return accepted;
        }
        catch (SmbConnectionLostException)
        {
            return accepted;
        }
        finally
        {
            if (handle is not null)
            {
                connection.Close(handle);
            }
        }
    }
}
