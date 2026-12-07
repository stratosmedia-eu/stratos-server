// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Realtime;

/// <summary>
/// The SignalR groups of <see cref="StratosHub"/> (GAPS #47). A connection joins one group per library its profile may
/// see, and the admin group when it belongs to a server admin; events go to the group they concern, so a client never
/// hears of a library it may not see (D-13).
/// </summary>
internal static class HubGroups
{
    /// <summary>
    /// The group of the server admins' connections. They receive the events of every library, also libraries made after they
    /// connected: <see cref="ForLibraryEvent"/> names it for every library event (scan progress, item events), so it must stay
    /// (ADMNET-01h.2). Administration events go to <see cref="AdminEvents"/> instead.
    /// </summary>
    public const string Admins = "admins";

    /// <summary>
    /// The group that receives server-administration events (<c>JobProgress</c>, <c>LibraryRootOffline</c>): the connections of
    /// server admins that came from the home network as the administration port counts it (D-37, ADMNET-01g.2). A server admin
    /// connected from elsewhere is in <see cref="Admins"/> for the library events but never in this group.
    /// </summary>
    public const string AdminEvents = "admin-events";

    /// <summary>Gets the group of the connections of one profile, on all its devices (PROG-01: playback sync).</summary>
    /// <param name="profileId">The profile.</param>
    /// <returns>The group name.</returns>
    public static string Profile(Guid profileId) => $"profile:{profileId:N}";

    /// <summary>Gets the group of the connections that may see a library.</summary>
    /// <param name="libraryId">The library.</param>
    /// <returns>The group name.</returns>
    public static string Library(Guid libraryId) => $"library:{libraryId:N}";

    /// <summary>
    /// Gets the groups that receive an event of a library: the library's own group, plus the admin group (admins are
    /// members of no library group but those of home videos they may see, whose item events go to that group alone).
    /// </summary>
    /// <param name="libraryId">The library the event concerns.</param>
    /// <returns>The group names.</returns>
    public static IReadOnlyList<string> ForLibraryEvent(Guid libraryId) => [Library(libraryId), Admins];
}
