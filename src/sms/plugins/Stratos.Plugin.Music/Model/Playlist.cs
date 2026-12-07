// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Model;

/// <summary>A profile's playlist: a name and tracks in order (GLOSSARY: playlist).</summary>
public sealed record Playlist
{
    /// <summary>The longest name.</summary>
    public const int MaxNameLength = 200;

    /// <summary>The most tracks a playlist holds.</summary>
    public const int MaxTracks = 10_000;

    private Playlist(Guid id, Guid profileId, string name, IReadOnlyList<Guid> trackIds, DateTimeOffset dateCreated, DateTimeOffset dateModified)
    {
        Id = id;
        ProfileId = profileId;
        Name = name;
        TrackIds = trackIds;
        DateCreated = dateCreated;
        DateModified = dateModified;
    }

    /// <summary>Gets the playlist's ID.</summary>
    public Guid Id { get; }

    /// <summary>Gets the profile it belongs to.</summary>
    public Guid ProfileId { get; }

    /// <summary>Gets its name.</summary>
    public string Name { get; }

    /// <summary>Gets its tracks in order; a track may appear twice.</summary>
    public IReadOnlyList<Guid> TrackIds { get; }

    /// <summary>Gets when it was made.</summary>
    public DateTimeOffset DateCreated { get; }

    /// <summary>Gets when it last changed.</summary>
    public DateTimeOffset DateModified { get; }

    /// <summary>Makes a playlist, checking its name and size.</summary>
    /// <param name="id">The ID.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="name">The name; cleaned with <see cref="MusicText.Clean"/>.</param>
    /// <param name="trackIds">The tracks in order.</param>
    /// <param name="dateCreated">When it was made.</param>
    /// <param name="dateModified">When it last changed; not before <paramref name="dateCreated"/>.</param>
    /// <returns>The playlist, or <c>null</c> when the name is empty or too long, or there are too many tracks.</returns>
    public static Playlist? Create(Guid id, Guid profileId, string? name, IEnumerable<Guid> trackIds, DateTimeOffset dateCreated, DateTimeOffset dateModified)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        if (id == Guid.Empty || profileId == Guid.Empty)
        {
            throw new ArgumentException("A playlist needs an ID and a profile.", id == Guid.Empty ? nameof(id) : nameof(profileId));
        }

        var trimmed = name?.Trim();
        var clean = MusicText.Clean(trimmed);
        Guid[] tracks = [.. trackIds];
        return clean is null || trimmed is not { Length: <= MaxNameLength } || tracks.Length > MaxTracks || tracks.Contains(Guid.Empty)
            ? null
            : new Playlist(id, profileId, clean, tracks, dateCreated, dateModified < dateCreated ? dateCreated : dateModified);
    }
}
