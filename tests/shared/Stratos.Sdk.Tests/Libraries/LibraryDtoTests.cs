// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Libraries;

namespace Stratos.Sdk.Tests.Libraries;

/// <summary>
/// Snapshot tests for the library contracts.
/// </summary>
public sealed class LibraryDtoTests
{
    private static readonly Guid _libraryId = Guid.Parse("0199c1a0-0000-7000-8000-000000000010");
    private static readonly DateTimeOffset _now = new(2026, 10, 10, 8, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies the wire form of a library as a server admin sees it, with its roots.
    /// </summary>
    [Fact]
    public void Serialize_LibraryForAdmin_MatchesSnapshot()
    {
        // Arrange
        var library = new LibraryDto(
            _libraryId,
            "Movies",
            MediaType.Video,
            _now,
            _now.AddHours(1),
            [new LibraryRootDto(StorageKind.Local, "/media/movies"), new LibraryRootDto(StorageKind.Smb, "smb://nas.test/media/movies")],
            _now.AddHours(2),
            LibraryContent.Films);

        // Assert
        JsonSnapshot.ShouldMatch(library, """
            {
              "id": "0199c1a0-0000-7000-8000-000000000010",
              "name": "Movies",
              "mediaType": "video",
              "createdAt": "2026-10-10T08:00:00Z",
              "updatedAt": "2026-10-10T09:00:00Z",
              "roots": [
                { "kind": "local", "location": "/media/movies" },
                { "kind": "smb", "location": "smb://nas.test/media/movies" }
              ],
              "lastScanAt": "2026-10-10T10:00:00Z",
              "content": "films"
            }
            """);
    }

    /// <summary>
    /// Verifies that a library carries the addresses of its card picture and its icon (LIB-08), in camelCase.
    /// </summary>
    [Fact]
    public void Serialize_LibraryWithArtwork_CarriesCoverAndIconUrls()
    {
        // Arrange
        var library = new LibraryDto(
            _libraryId,
            "Audiobooks",
            MediaType.Audiobook,
            _now,
            _now,
            CoverUrl: $"/api/v1/libraries/{_libraryId:D}/cover",
            IconUrl: $"/api/v1/libraries/{_libraryId:D}/icon");

        // Assert
        JsonSnapshot.ShouldMatch(library, """
            {
              "id": "0199c1a0-0000-7000-8000-000000000010",
              "name": "Audiobooks",
              "mediaType": "audiobook",
              "createdAt": "2026-10-10T08:00:00Z",
              "updatedAt": "2026-10-10T08:00:00Z",
              "coverUrl": "/api/v1/libraries/0199c1a0-0000-7000-8000-000000000010/cover",
              "iconUrl": "/api/v1/libraries/0199c1a0-0000-7000-8000-000000000010/icon"
            }
            """);
    }

    /// <summary>
    /// Verifies that a library sent to a non-admin carries no roots, so server paths do not leak.
    /// </summary>
    [Fact]
    public void Serialize_LibraryForViewer_OmitsRootsAndLastScan()
    {
        // Arrange
        var library = new LibraryDto(_libraryId, "Audiobooks", MediaType.Audiobook, _now, _now);

        // Assert
        JsonSnapshot.ShouldMatch(library, """
            {
              "id": "0199c1a0-0000-7000-8000-000000000010",
              "name": "Audiobooks",
              "mediaType": "audiobook",
              "createdAt": "2026-10-10T08:00:00Z",
              "updatedAt": "2026-10-10T08:00:00Z"
            }
            """);
    }

    /// <summary>
    /// Verifies the wire form of a create-library request.
    /// </summary>
    [Fact]
    public void Serialize_CreateLibraryRequest_MatchesSnapshot()
    {
        // Arrange
        var request = new CreateLibraryRequest("Comics", MediaType.Comic, [new LibraryRootDto(StorageKind.Local, "/media/comics")]);

        // Assert
        JsonSnapshot.ShouldMatch(request, """
            {
              "name": "Comics",
              "mediaType": "comic",
              "roots": [ { "kind": "local", "location": "/media/comics" } ]
            }
            """);
    }

    /// <summary>
    /// Verifies that a create request names a video library's content and that an update request leaves it out when it is not changed.
    /// </summary>
    [Fact]
    public void Serialize_ContentOfRequests_MatchesSnapshot()
    {
        // Assert
        JsonSnapshot.ShouldMatch(
            new CreateLibraryRequest("Series", MediaType.Video, [new LibraryRootDto(StorageKind.Local, "/media/series")], LibraryContent.Series),
            """
            { "name": "Series", "mediaType": "video", "roots": [ { "kind": "local", "location": "/media/series" } ], "content": "series" }
            """);
        JsonSnapshot.ShouldMatch(
            new UpdateLibraryRequest("Series", [new LibraryRootDto(StorageKind.Local, "/media/series")]),
            """
            { "name": "Series", "roots": [ { "kind": "local", "location": "/media/series" } ], "confirmItemRemoval": false }
            """);
    }

    /// <summary>
    /// Verifies the wire form of scan progress, with a known total and while the total is unknown.
    /// </summary>
    [Fact]
    public void Serialize_ScanProgress_MatchesSnapshotWithAndWithoutTotal()
    {
        // Assert
        JsonSnapshot.ShouldMatch(new ScanProgressDto(_libraryId, ScanPhase.FetchingMetadata, 40, 120), """
            { "libraryId": "0199c1a0-0000-7000-8000-000000000010", "phase": "fetchingMetadata", "scanned": 40, "total": 120 }
            """);
        JsonSnapshot.ShouldMatch(new ScanProgressDto(_libraryId, ScanPhase.Discovering, 7), """
            { "libraryId": "0199c1a0-0000-7000-8000-000000000010", "phase": "discovering", "scanned": 7 }
            """);
    }
}
