// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Threading.Channels;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Local;

namespace Stratos.Storage.Tests.Local;

/// <summary>The watcher of local roots (LIB-04.1), on real folders in the temp folder.</summary>
[Collection("Local storage watchers")]
public sealed class LocalStorageWatcherTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-watch-{Guid.NewGuid():N}");

    /// <summary>Creates the folder the tests watch.</summary>
    public LocalStorageWatcherTests() => Directory.CreateDirectory(_folder);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that a root whose folder does not exist is offline, not watched as empty.</summary>
    [Fact]
    public void Watch_MissingFolder_ReturnsOffline()
    {
        // Arrange
        var watcher = new LocalStorageWatcher();

        // Act
        var result = watcher.Watch(new StorageRoot(StorageKind.Local, Path.Combine(_folder, "gone")), _ => { });

        // Assert
        result.IsFailure.Should().BeTrue();
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
    }

    /// <summary>Verifies that a file created in a sub-folder is reported with its path relative to the root.</summary>
    [Fact]
    public async Task Watch_FileCreatedInSubfolder_ReportsItsPath()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_folder, "Films"));
        var changes = Channel.CreateUnbounded<StorageChange>();
        var watcher = new LocalStorageWatcher();
        using var watch = watcher.Watch(new StorageRoot(StorageKind.Local, _folder), change => changes.Writer.TryWrite(change)).Value;

        // Act
        var reported = await WaitForAsync(changes, "Films/Arrival (2016).mkv", Path.Combine(_folder, "Films", "Arrival (2016).mkv"));

        // Assert
        reported.Should().OnlyContain(change => change.Path == "Films/Arrival (2016).mkv");
    }

    /// <summary>Verifies that a watch that was disposed reports nothing more.</summary>
    [Fact]
    public async Task Watch_Disposed_ReportsNothing()
    {
        // Arrange
        var count = 0;
        var watcher = new LocalStorageWatcher();
        watcher.Watch(new StorageRoot(StorageKind.Local, _folder), _ => Interlocked.Increment(ref count)).Value.Dispose();
        var changes = Channel.CreateUnbounded<StorageChange>();
        using var live = watcher.Watch(new StorageRoot(StorageKind.Local, _folder), change => changes.Writer.TryWrite(change)).Value;

        // Act: the live watch sees the file, so the disposed one has had its chance too.
        await WaitForAsync(changes, "a.mkv", Path.Combine(_folder, "a.mkv"));

        // Assert
        count.Should().Be(0);
    }

    /// <summary>
    /// Writes the file until the watch reports it. A watch starts listening a moment after <c>Watch</c> returns, so one
    /// write on a loaded machine can be missed; the loop waits up to a minute rather than a fixed window. When the system refuses the watch
    /// altogether, the test is skipped with that reason (testing.md: never a silent pass).
    /// </summary>
    private static async Task<List<StorageChange>> WaitForAsync(Channel<StorageChange> changes, string path, string file)
    {
        var token = TestContext.Current.CancellationToken;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var reported = new List<StorageChange>();
        var expected = new StorageChange(path);
        while (!reported.Contains(expected))
        {
            await File.WriteAllTextAsync(file, "x", token);
            while (changes.Reader.TryRead(out var change))
            {
                // A watcher that cannot register with the system (Linux: fs.inotify.max_user_watches or max_user_instances
                // used up, which a busy build machine does) reports an error, never a file. That says nothing about the code.
                Assert.SkipWhen(change.IsLostTrack, "The system refused the file watch (on Linux the inotify limits are used up); nothing can be said about the watcher.");
                reported.Add(change);
            }

            if (!reported.Contains(expected))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
            }
        }

        return reported;
    }

    /// <summary>Verifies how a full path from an event becomes a storage path.</summary>
    /// <param name="relative">The path below the root, with '/' for the separator.</param>
    /// <param name="expected">The storage path reported.</param>
    [Theory]
    [InlineData("", "")]
    [InlineData("a.mkv", "a.mkv")]
    [InlineData("Shows/Andor/e01.mkv", "Shows/Andor/e01.mkv")]
    public void ToStoragePath_PathBelowRoot_ReturnsRelativePath(string relative, string expected)
    {
        // Arrange
        var full = Path.Join(_folder, relative.Replace('/', Path.DirectorySeparatorChar));

        // Act
        var path = LocalStorageWatcher.ToStoragePath(_folder, full);

        // Assert
        path.Should().Be(expected);
    }

    /// <summary>Verifies that a path outside the root is reported as the root, and an invalid name as its folder.</summary>
    [Fact]
    public void ToStoragePath_OutsideOrInvalid_ReturnsRootOrFolder()
    {
        // Act
        var outside = LocalStorageWatcher.ToStoragePath(_folder, Path.GetTempPath());
        var invalid = LocalStorageWatcher.ToStoragePath(_folder, Path.Join(_folder, "Films", "bad\u0001name.mkv"));

        // Assert
        outside.Should().BeEmpty();
        invalid.Should().Be("Films");
    }
}
