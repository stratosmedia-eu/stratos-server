// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Threading.Channels;
using SMBLibrary;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Smb;

namespace Stratos.Storage.Tests.Smb;

/// <summary>The watcher of SMB roots (NSRC-06).</summary>
/// <param name="samba">The Samba server shared by the test assembly.</param>
public sealed class SmbStorageWatcherTests(SambaFixture samba)
{
    /// <summary>Verifies that the names of a notification become storage paths below the root, and an unusable name becomes its folder.</summary>
    [Fact]
    public void ToChanges_Notification_ReturnsPathsBelowRoot()
    {
        // Arrange
        var buffer = FileNotifyInformation.GetBytes(
        [
            new FileNotifyInformation { Action = FileAction.Added, FileName = "Films\\Arrival (2016).mkv" },
            new FileNotifyInformation { Action = FileAction.Modified, FileName = "Films\\bad:name.mkv" },
        ]);

        // Act
        var changes = SmbStorageWatcher.ToChanges(buffer);

        // Assert
        changes.Should().Equal(new StorageChange("Films/Arrival (2016).mkv"), new StorageChange("Films"));
    }

    /// <summary>Verifies that an empty answer (the server's buffer overflowed) means that the watcher lost track.</summary>
    [Fact]
    public void ToChanges_EmptyBuffer_ReportsLostTrack()
    {
        // Act
        var changes = SmbStorageWatcher.ToChanges([]);

        // Assert
        changes.Should().ContainSingle().Which.IsLostTrack.Should().BeTrue();
    }

    /// <summary>Verifies that a location that is not an SMB address is refused at once.</summary>
    [Fact]
    public void Watch_InvalidLocation_ReturnsOffline()
    {
        // Arrange
        using var provider = new SmbStorageProvider(new SmbStorageOptions(), TimeProvider.System);
        var watcher = new SmbStorageWatcher(provider);

        // Act
        var result = watcher.Watch(new StorageRoot(StorageKind.Smb, "not-an-address"), _ => { });

        // Assert
        result.IsFailure.Should().BeTrue();
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
    }

    /// <summary>Verifies that the configured renewal interval reaches the running watch.</summary>
    [Fact]
    public void Watch_ConfiguredRenewalInterval_ReachesSmbWatch()
    {
        // Arrange
        var interval = TimeSpan.FromSeconds(30);
        using var provider = new SmbStorageProvider(new SmbStorageOptions { WatchRenewalInterval = interval }, TimeProvider.System);
        var watcher = new SmbStorageWatcher(provider);

        // Act
        var result = watcher.Watch(new StorageRoot(StorageKind.Smb, "smb://example.com/share/folder"), _ => { });

        // Assert
        result.IsSuccess.Should().BeTrue();
        using var watch = (SmbWatch)result.Value;
        watch.RenewAfter.Should().Be(interval);
    }

    /// <summary>Verifies that the renewal interval defaults to five minutes when not specified.</summary>
    [Fact]
    public void Watch_DefaultRenewalInterval_IsFiveMinutes()
    {
        // Arrange
        using var provider = new SmbStorageProvider(new SmbStorageOptions(), TimeProvider.System);
        var watcher = new SmbStorageWatcher(provider);

        // Act
        var result = watcher.Watch(new StorageRoot(StorageKind.Smb, "smb://example.com/share/folder"), _ => { });

        // Assert
        result.IsSuccess.Should().BeTrue();
        using var watch = (SmbWatch)result.Value;
        watch.RenewAfter.Should().Be(TimeSpan.FromMinutes(5));
    }

    /// <summary>
    /// Verifies against a Samba server that a file another client copies into a folder below the watched root is reported
    /// without any scan: the notification is for the whole tree.
    /// </summary>
    [Fact]
    public async Task Watch_FileCreatedByAnotherClient_ReportsItsPath()
    {
        // Arrange
        var cancel = TestContext.Current.CancellationToken;
        var changes = Channel.CreateUnbounded<StorageChange>();
        using var provider = new SmbStorageProvider(new SmbStorageOptions { WatchRenewalInterval = TimeSpan.FromSeconds(30) }, TimeProvider.System);
        var watcher = new SmbStorageWatcher(provider);
        var folder = "watch-" + Guid.NewGuid().ToString("N")[..8];
        await samba.CreateFileOnScratchAsync($"{folder}/placeholder.txt", cancel);
        using var watch = watcher.Watch(samba.GetRoot("scratch/" + folder, samba.GetCredentials()), change => changes.Writer.TryWrite(change)).Value;

        // Act: the watch connects in the background, so files are copied again until one is reported. On a loaded machine (a full
        // test run, a shared CI runner) the connection can take a minute, so the wait is long; it ends the moment a change arrives.
        var reported = new List<StorageChange>();
        var attempt = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!reported.Any(IsBelowFilms) && clock.Elapsed < TimeSpan.FromMinutes(4))
        {
            await samba.CreateFileOnScratchAsync($"{folder}/Films/Arrival{attempt++}.mkv", cancel);
            using var poll = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            poll.CancelAfter(TimeSpan.FromSeconds(1));
            try
            {
                // Wakes at once when a change is reported; a quiet second ends the poll and the next file is copied.
                while (await changes.Reader.WaitToReadAsync(poll.Token))
                {
                    while (changes.Reader.TryRead(out var change))
                    {
                        reported.Add(change);
                    }

                    if (reported.Any(IsBelowFilms))
                    {
                        break;
                    }
                }
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                // Nothing came within the second: copy another file.
            }
        }

        // Assert
        reported.Should().Contain(change => IsBelowFilms(change), "a file created below the watched folder is reported within four minutes ({0} files copied)", attempt);
    }

    /// <summary>
    /// Verifies against a Samba server that a quiet root, watched with a short renewal interval, reports nothing: renewing
    /// the notification request is not a change, and it must not make the watcher report that it lost track of the root.
    /// </summary>
    [Fact]
    public async Task Watch_QuietRootAcrossRenewals_ReportsNothing()
    {
        // Arrange
        var cancel = TestContext.Current.CancellationToken;
        var changes = Channel.CreateUnbounded<StorageChange>();
        using var provider = new SmbStorageProvider(new SmbStorageOptions { WatchRenewalInterval = TimeSpan.FromSeconds(2) }, TimeProvider.System);
        var watcher = new SmbStorageWatcher(provider);
        var folder = "quiet-" + Guid.NewGuid().ToString("N")[..8];
        await samba.CreateFileOnScratchAsync($"{folder}/placeholder.txt", cancel);
        using var watch = watcher.Watch(samba.GetRoot("scratch/" + folder, samba.GetCredentials()), change => changes.Writer.TryWrite(change)).Value;

        // Act: the watch connects in the background and renews its request every two seconds; nothing changes in the folder.
        await Task.Delay(TimeSpan.FromSeconds(20), cancel);

        // Assert
        changes.Reader.TryRead(out var first).Should().BeFalse("the quiet root reported {0}", first);
    }

    /// <summary>
    /// Verifies on a real share (<c>STRATOS_TEST_SMB</c>) that a quiet root, watched with a short renewal interval, reports no
    /// lost track. A NAS may not answer a cancelled change request in time; the watch then reconnects, and that reconnect
    /// must not make the watcher rescan the whole root every few minutes (GAPS #98).
    /// </summary>
    [Fact]
    public async Task Watch_RealShareQuietAcrossRenewals_ReportsNothing()
    {
        // Arrange
        var location = Environment.GetEnvironmentVariable(SmbRealShareFixture.LocationVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(location), $"Needs a real SMB share in {SmbRealShareFixture.LocationVariable}; it is not set.");
        var cancel = TestContext.Current.CancellationToken;
        var credentials = Environment.GetEnvironmentVariable(SmbRealShareFixture.UserVariable) is { Length: > 0 } user
            ? new StorageCredentials(user, Environment.GetEnvironmentVariable(SmbRealShareFixture.PasswordVariable) ?? string.Empty)
            : null;
        var changes = Channel.CreateUnbounded<StorageChange>();
        using var provider = new SmbStorageProvider(new SmbStorageOptions { WatchRenewalInterval = TimeSpan.FromSeconds(2) }, TimeProvider.System);
        var watcher = new SmbStorageWatcher(provider);
        using var watch = watcher.Watch(new StorageRoot(StorageKind.Smb, location!, credentials), change => changes.Writer.TryWrite(change)).Value;

        // Act: the watch renews its request every two seconds for 40 seconds; nothing changes in the share meanwhile.
        await Task.Delay(TimeSpan.FromSeconds(40), cancel);

        // Assert
        changes.Reader.TryRead(out var first).Should().BeFalse("the quiet root reported {0}", first);
    }

    private static bool IsBelowFilms(StorageChange change) => change.Path is { } path && path.StartsWith("Films", StringComparison.Ordinal);
}
