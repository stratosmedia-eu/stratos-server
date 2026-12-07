// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Libraries;

/// <summary>
/// Snapshot tests for the "can the server read this location" contracts.
/// </summary>
public sealed class StorageTestDtoTests
{
    /// <summary>
    /// Verifies the wire form of a test of a network share with a user name and password.
    /// </summary>
    [Fact]
    public void Serialize_RequestWithCredentials_MatchesSnapshot()
    {
        // Arrange
        var request = new StorageTestRequest(StorageKind.Smb, "smb://nas.test/media/movies", "reader", "s3cret", "HOME");

        // Assert
        JsonSnapshot.ShouldMatch(request, """
            {
              "kind": "smb",
              "location": "smb://nas.test/media/movies",
              "userName": "reader",
              "password": "s3cret",
              "domain": "HOME"
            }
            """);
    }

    /// <summary>
    /// Verifies that a request needs only the kind and the location: no credentials means guest access.
    /// </summary>
    [Fact]
    public void Deserialize_RequestWithoutCredentials_LeavesThemNull()
    {
        // Arrange
        const string Json = """{ "kind": "smb", "location": "smb://nas.test/media" }""";

        // Act
        var request = JsonSerializer.Deserialize<StorageTestRequest>(Json, StratosJson.Options);

        // Assert
        request.Should().Be(new StorageTestRequest(StorageKind.Smb, "smb://nas.test/media"));
    }

    /// <summary>
    /// Verifies that the text form of a request shows neither the user name nor the password.
    /// </summary>
    [Fact]
    public void ToString_RequestWithCredentials_ShowsNoSecret()
    {
        // Arrange
        var request = new StorageTestRequest(StorageKind.Smb, "smb://nas.test/media", "reader", "s3cret", "HOME");

        // Act
        var text = request.ToString();

        // Assert
        text.Should().Contain("smb://nas.test/media").And.NotContainAny("reader", "s3cret", "HOME");
    }

    /// <summary>
    /// Verifies the wire form of a successful test: the flag for credentials, never the credentials.
    /// </summary>
    [Fact]
    public void Serialize_ReachableResponse_MatchesSnapshot()
    {
        // Arrange
        var response = new StorageTestResponse(Reachable: true, HasCredentials: true, EntryCount: 12);

        // Assert
        JsonSnapshot.ShouldMatch(response, """
            { "reachable": true, "hasCredentials": true, "entryCount": 12 }
            """);
    }

    /// <summary>
    /// Verifies the wire form of a failed test: a stable code and a sentence.
    /// </summary>
    [Fact]
    public void Serialize_UnreachableResponse_MatchesSnapshot()
    {
        // Arrange
        var response = new StorageTestResponse(false, false, ErrorCode: "storage.offline", Message: "The storage cannot be reached.");

        // Assert
        JsonSnapshot.ShouldMatch(response, """
            {
              "reachable": false,
              "hasCredentials": false,
              "errorCode": "storage.offline",
              "message": "The storage cannot be reached."
            }
            """);
    }
}
