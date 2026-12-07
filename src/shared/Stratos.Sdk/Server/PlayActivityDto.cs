// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// The body of <c>GET /api/v1/system/activity/history</c> (SSM-10.2): plays and watch time per UTC day. No titles and no
/// names. Server admins on the administration port.
/// </summary>
/// <param name="Days">One entry per day, oldest first, including days without activity.</param>
public sealed record PlayHistoryDto(IReadOnlyList<PlayHistoryDayDto> Days);

/// <summary>One UTC day of play activity.</summary>
/// <param name="Day">The day, <c>yyyy-MM-dd</c>.</param>
/// <param name="Plays">The plays that started that day.</param>
/// <param name="WatchMs">The milliseconds watched that day.</param>
public sealed record PlayHistoryDayDto(string Day, int Plays, long WatchMs);

/// <summary>
/// The body of <c>GET /api/v1/system/activity/top</c> (SSM-10.2): the most played items and the most active profiles over
/// a period. Items go through the caller's visibility filter (D-13). Server admins on the administration port.
/// </summary>
/// <param name="Days">The length of the period in days (7 or 30).</param>
/// <param name="Items">The most played items the caller may see.</param>
/// <param name="Users">The profiles that watched most.</param>
public sealed record TopActivityDto(int Days, IReadOnlyList<TopItemDto> Items, IReadOnlyList<TopUserDto> Users);

/// <summary>One item in the top list.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Title">The item's title.</param>
/// <param name="Plays">The plays in the period.</param>
/// <param name="WatchMs">The milliseconds watched in the period.</param>
public sealed record TopItemDto(Guid ItemId, string Title, int Plays, long WatchMs);

/// <summary>One profile in the top list.</summary>
/// <param name="ProfileId">The profile.</param>
/// <param name="Name">The profile's name.</param>
/// <param name="Plays">The plays in the period.</param>
/// <param name="WatchMs">The milliseconds watched in the period.</param>
public sealed record TopUserDto(Guid ProfileId, string Name, int Plays, long WatchMs);
