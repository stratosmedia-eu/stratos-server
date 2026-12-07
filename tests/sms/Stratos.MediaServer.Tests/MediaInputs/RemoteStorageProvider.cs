// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Tests.MediaInputs;

/// <summary>
/// A storage provider for files that are not on the local file system (it claims <see cref="StorageKind.Smb"/>): files
/// are byte arrays, streams record where they were read from.
/// </summary>
internal sealed class RemoteStorageProvider : IStorageProvider
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<long> _reads = new();
    private int _opened;

    /// <summary>Gets a root of this provider.</summary>
    public static StorageRoot Root { get; } = new(StorageKind.Smb, "smb://nas/media");

    /// <inheritdoc/>
    public StorageKind Kind => StorageKind.Smb;

    /// <summary>Gets or sets a value indicating whether every call answers "offline".</summary>
    public bool Offline { get; set; }

    /// <summary>Gets the positions at which reads started, in every stream opened so far.</summary>
    public IReadOnlyCollection<long> ReadPositions => _reads;

    /// <summary>Gets or sets what runs before a file is opened, with its path; an error it returns is the answer instead.</summary>
    public Func<string, Task<Error?>>? BeforeOpen { get; set; }

    /// <summary>Gets how many streams were opened.</summary>
    public int Opened => _opened;

    /// <summary>Adds a file.</summary>
    /// <param name="path">Its path below the root.</param>
    /// <param name="content">Its bytes.</param>
    public void Add(string path, byte[] content) => _files[path] = content;

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<StorageEntry>>> ListAsync(StorageRoot root, string path, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The media input tests never list.");

    /// <inheritdoc/>
    public Task<Result<StorageEntry>> StatAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
    {
        if (Check(path) is { } error)
        {
            return Task.FromResult(Result.Failure<StorageEntry>(error));
        }

        Result<StorageEntry> entry = _files.TryGetValue(path, out var content)
            ? new StorageEntry(path, false, content.Length, DateTimeOffset.UnixEpoch)
            : _files.Keys.Any(file => file.StartsWith(path + "/", StringComparison.Ordinal))
                ? new StorageEntry(path, true, 0, DateTimeOffset.UnixEpoch)
                : StorageErrors.NotFound;
        return Task.FromResult(entry);
    }

    /// <inheritdoc/>
    public async Task<Result<Stream>> OpenReadAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
    {
        if (Check(path) is { } error)
        {
            return error;
        }

        if (BeforeOpen is { } before && await before(path) is { } refused)
        {
            return refused;
        }

        if (!_files.TryGetValue(path, out var content))
        {
            return StorageErrors.NotFound;
        }

        Interlocked.Increment(ref _opened);
        return new RecordingStream(content, _reads);
    }

    private Error? Check(string path) =>
        !StoragePath.IsValid(path) ? StorageErrors.PathInvalid
        : Offline ? StorageErrors.Offline("The test share is switched off.")
        : null;

    /// <summary>A read-only memory stream that records the position of every read that does not follow the previous one.</summary>
    private sealed class RecordingStream(byte[] content, ConcurrentQueue<long> reads) : MemoryStream(content, writable: false)
    {
        private long _next = -1;

        // MemoryStream hands a derived class's span reads to Stream, which calls this overload: every read ends here.
        public override int Read(byte[] buffer, int offset, int count)
        {
            Record();
            var read = base.Read(buffer, offset, count);
            _next = Position;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var array = new byte[buffer.Length];
            var read = Read(array, 0, array.Length);
            array.AsSpan(0, read).CopyTo(buffer);
            return read;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Read(buffer.Span));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.FromResult(Read(buffer, offset, count));

        private void Record()
        {
            if (Position != _next)
            {
                reads.Enqueue(Position);
            }
        }
    }
}
