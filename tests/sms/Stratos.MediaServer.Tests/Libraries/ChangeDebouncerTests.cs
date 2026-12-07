// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Scanning;
using Stratos.MediaServer.Scanning;
using Stratos.MediaServer.Tests.Identity;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>The debounce and coalescing of watched changes (LIB-04.1), on a clock the test moves.</summary>
public sealed class ChangeDebouncerTests
{
    private static readonly TimeSpan _quiet = TimeSpan.FromSeconds(10);
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero));
    private readonly Guid _library = Guid.CreateVersion7();
    private readonly Guid _root = Guid.CreateVersion7();

    /// <summary>Verifies that nothing starts before the root has been quiet for the whole quiet time.</summary>
    [Fact]
    public void Dispatch_BeforeQuietTime_StartsNothing()
    {
        // Arrange
        var debouncer = new ChangeDebouncer(_quiet, _time);
        debouncer.Changed(_library, _root, "Films/Arrival (2016).mkv");
        _time.Advance(TimeSpan.FromSeconds(9));

        // Act
        var started = debouncer.Dispatch(_ => true);

        // Assert
        started.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that every change restarts the quiet time, and that the changes of the quiet time end in one incremental
    /// scan of their folder, which never accepts mass-missing.
    /// </summary>
    [Fact]
    public void Dispatch_ChangesKeepComing_WaitsAndCoalescesThem()
    {
        // Arrange
        var debouncer = new ChangeDebouncer(_quiet, _time);
        for (var second = 0; second < 30; second += 5)
        {
            debouncer.Changed(_library, _root, $"Films/part{second}.mkv");
            _time.Advance(TimeSpan.FromSeconds(5));
        }

        var duringChanges = debouncer.Dispatch(_ => true);
        _time.Advance(TimeSpan.FromSeconds(5));

        // Act
        var started = debouncer.Dispatch(_ => true);
        var again = debouncer.Dispatch(_ => true);

        // Assert
        duringChanges.Should().BeEmpty();
        started.Should().Equal(new ScanRequest(_library, ScanMode.Incremental, AcceptMassMissing: false, _root, "Films"));
        again.Should().BeEmpty();
    }

    /// <summary>Verifies that a root whose changes never stop is scanned once the maximum wait since its first change has passed (GAPS #49).</summary>
    [Fact]
    public void Dispatch_ChangesNeverStop_StartsAfterTheMaximumWait()
    {
        // Arrange
        var debouncer = new ChangeDebouncer(_quiet, _time, TimeSpan.FromSeconds(60));
        var before = new List<ScanRequest>();
        for (var second = 0; second < 55; second += 5)
        {
            debouncer.Changed(_library, _root, $"Downloads/part{second}.mkv");
            _time.Advance(TimeSpan.FromSeconds(5));
            before.AddRange(debouncer.Dispatch(_ => true));
        }

        // Act
        debouncer.Changed(_library, _root, "Downloads/last.mkv");
        _time.Advance(TimeSpan.FromSeconds(5));
        var started = debouncer.Dispatch(_ => true);

        // Assert
        before.Should().BeEmpty();
        started.Should().Equal(new ScanRequest(_library, ScanMode.Incremental, AcceptMassMissing: false, _root, "Downloads"));
    }

    /// <summary>Verifies that nested folders are merged into the outer one, and a change in the root scans the whole root.</summary>
    [Fact]
    public void Dispatch_NestedAndRootChanges_ScansTheWholeRootOnce()
    {
        // Arrange
        var debouncer = new ChangeDebouncer(_quiet, _time);
        debouncer.Changed(_library, _root, "Shows/Andor/Season 1/e01.mkv");
        debouncer.Changed(_library, _root, "Shows/Andor/Season 1");
        debouncer.Changed(_library, _root, "Dune (2021).mkv");
        _time.Advance(_quiet);

        // Act
        var started = debouncer.Dispatch(_ => true);

        // Assert
        started.Should().ContainSingle().Which.Folder.Should().BeNull();
    }

    /// <summary>Verifies that a library that is being scanned keeps its folders, which start one at a time after it.</summary>
    [Fact]
    public void Dispatch_LibraryBusy_QueuesFoldersAndRunsThemAfter()
    {
        // Arrange
        var debouncer = new ChangeDebouncer(_quiet, _time);
        debouncer.Changed(_library, _root, "Films/a.mkv");
        debouncer.Changed(_library, _root, "Shows/b.mkv");
        _time.Advance(_quiet);
        var busy = debouncer.Dispatch(_ => false);

        // Act
        var first = debouncer.Dispatch(_ => true);
        var second = debouncer.Dispatch(_ => true);
        var third = debouncer.Dispatch(_ => true);

        // Assert
        busy.Should().BeEmpty();
        first.Select(request => request.Folder).Should().Equal("Films");
        second.Select(request => request.Folder).Should().Equal("Shows");
        third.Should().BeEmpty();
    }

    /// <summary>Verifies that two libraries are started in the same call, each with its own root.</summary>
    [Fact]
    public void Dispatch_TwoLibraries_StartsOnePerLibrary()
    {
        // Arrange
        var debouncer = new ChangeDebouncer(_quiet, _time);
        var otherLibrary = Guid.CreateVersion7();
        var otherRoot = Guid.CreateVersion7();
        debouncer.Changed(_library, _root, "Films/a.mkv");
        debouncer.Changed(otherLibrary, otherRoot, "Music/b.flac");
        _time.Advance(_quiet);

        // Act
        var started = debouncer.Dispatch(_ => true);

        // Assert
        started.Select(request => (request.LibraryId, request.RootId)).Should().BeEquivalentTo([(_library, (Guid?)_root), (otherLibrary, (Guid?)otherRoot)]);
    }

    /// <summary>Verifies that a watcher that lost track scans the whole root once the root is quiet.</summary>
    [Fact]
    public void Dispatch_LostTrack_ScansTheWholeRootAfterTheQuietTime()
    {
        // Arrange
        var debouncer = new ChangeDebouncer(_quiet, _time);
        debouncer.Changed(_library, _root, "Films/a.mkv");
        debouncer.LostTrack(_library, _root);
        var early = debouncer.Dispatch(_ => true);
        _time.Advance(_quiet);

        // Act
        var started = debouncer.Dispatch(_ => true);

        // Assert
        early.Should().BeEmpty();
        started.Should().Equal(new ScanRequest(_library, ScanMode.Incremental, AcceptMassMissing: false, _root, null));
    }

    /// <summary>Verifies that a scheduled scan is ready at once, without the quiet time.</summary>
    [Fact]
    public void Due_ScheduledScan_StartsWithoutQuietTime()
    {
        // Arrange
        var debouncer = new ChangeDebouncer(_quiet, _time);

        // Act
        debouncer.Due(_library, _root);
        var started = debouncer.Dispatch(_ => true);

        // Assert
        started.Should().Equal(new ScanRequest(_library, ScanMode.Incremental, AcceptMassMissing: false, _root, null));
    }

    /// <summary>Verifies that a root that is no longer watched loses what was waiting for it.</summary>
    [Fact]
    public void Forget_WaitingChanges_StartsNothing()
    {
        // Arrange
        var debouncer = new ChangeDebouncer(_quiet, _time);
        debouncer.Changed(_library, _root, "Films/a.mkv");
        debouncer.Due(_library, _root);

        // Act
        debouncer.Forget(_library, _root);
        _time.Advance(_quiet);
        var started = debouncer.Dispatch(_ => true);

        // Assert
        started.Should().BeEmpty();
    }
}
