// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Storage.Smb;

/// <summary>
/// A read-only, seekable stream over one file on a share. It holds one connection for as long as it is
/// open and gives it back to the pool when it is disposed.
/// </summary>
/// <remarks>
/// <para>
/// The stream allocates no buffers of its own: it serves reads from the array the SMB client returned and
/// keeps the rest of that array as read-ahead. A small read therefore still asks the server for
/// <see cref="SmbStorageOptions.MinReadSize"/> bytes, and the reads that follow cost no request.
/// </para>
/// <para>Like every <see cref="Stream"/>, one instance is for one reader at a time.</para>
/// </remarks>
internal sealed class SmbReadStream : Stream
{
    private readonly SmbConnectionPool _pool;
    private readonly SmbConnection _connection;
    private readonly object _handle;
    private readonly long _length;
    private readonly int _minReadSize;

    private byte[] _chunk = [];
    private long _chunkStart;
    private long _position;
    private bool _disposed;

    /// <summary>Creates the stream for an open file.</summary>
    /// <param name="pool">The pool the connection goes back to.</param>
    /// <param name="connection">The connection, used by this stream alone until it is disposed.</param>
    /// <param name="handle">The handle of the file on that connection.</param>
    /// <param name="length">The size of the file in bytes.</param>
    /// <param name="minReadSize">The smallest number of bytes to ask the server for.</param>
    public SmbReadStream(SmbConnectionPool pool, SmbConnection connection, object handle, long length, int minReadSize)
    {
        _pool = pool;
        _connection = connection;
        _handle = handle;
        _length = length;
        _minReadSize = minReadSize;
    }

    /// <inheritdoc/>
    public override bool CanRead => !_disposed;

    /// <inheritdoc/>
    public override bool CanSeek => !_disposed;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => _length;

    /// <inheritdoc/>
    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!NeedsRequest(buffer.Length))
        {
            return CopyFromChunk(buffer);
        }

        Fetch(buffer.Length);
        return CopyFromChunk(buffer);
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (NeedsRequest(buffer.Length))
        {
            // The request blocks its thread until the server answers; it cannot be canceled half-way.
            var count = buffer.Length;
            await Task.Run(() => Fetch(count), CancellationToken.None).ConfigureAwait(false);
        }

        return CopyFromChunk(buffer.Span);
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        var target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "Unknown seek origin."),
        };
        if (target < 0)
        {
            throw new IOException("An attempt was made to move the position before the beginning of the stream.");
        }

        _position = target;
        return target;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException("The stream is read-only.");

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream is read-only.");

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            await Task.Run(Release).ConfigureAwait(false);
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            Release();
        }

        base.Dispose(disposing);
    }

    private void Release()
    {
        _chunk = [];
        try
        {
            _connection.Close(_handle);
        }
        finally
        {
            // Whatever closing the handle did, the slot goes back: a lost slot is never found again (GAPS #87).
            _pool.Return(_connection);
        }
    }

    /// <summary>Tells whether the next read needs bytes the stream does not hold: not at the end, and outside the current chunk.</summary>
    private bool NeedsRequest(int count) =>
        count > 0 && _position < _length && (_position < _chunkStart || _position >= _chunkStart + _chunk.Length);

    private void Fetch(int count)
    {
        var size = (int)Math.Min(Math.Min(Math.Max(count, _minReadSize), _connection.MaxReadSize), _length - _position);
        _chunk = _connection.Read(_handle, _position, size);
        _chunkStart = _position;
    }

    private int CopyFromChunk(Span<byte> buffer)
    {
        var offset = _position - _chunkStart;
        if (buffer.IsEmpty || offset < 0 || offset >= _chunk.Length)
        {
            // At or behind the end, or the file shrank and the server had nothing left.
            return 0;
        }

        var count = (int)Math.Min(buffer.Length, _chunk.Length - offset);
        _chunk.AsSpan((int)offset, count).CopyTo(buffer);
        _position += count;
        return count;
    }
}
