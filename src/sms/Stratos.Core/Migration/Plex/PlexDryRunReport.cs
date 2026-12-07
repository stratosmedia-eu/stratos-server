// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;

namespace Stratos.Core.Migration.Plex;

/// <summary>What an import of a Plex database would do, as counts only (MIG-01.2). Titles, names and paths never appear.</summary>
/// <param name="Items">Per kind of Plex item: how many matched by which rule, and how many did not.</param>
/// <param name="WatchStates">What the watch-state rows would become.</param>
/// <param name="Accounts">Per Plex account: its rows and whether it is mapped to a profile.</param>
/// <param name="Markers">Intro and credits markers, by kind.</param>
/// <param name="Collections">Collections and their members.</param>
/// <param name="Playlists">Playlists and their members.</param>
/// <param name="SmartPlaylists">Playlists Plex builds from a query; they have no members to import.</param>
/// <param name="Posters">Items and collections with a poster the user chose, by where it comes from.</param>
/// <param name="FilesTotal">How many Plex files there are.</param>
/// <param name="FilesUnderMappedRoot">How many of them lie under a mapped folder.</param>
public sealed record PlexDryRunReport(
    IReadOnlyDictionary<PlexItemKind, PlexKindCounts> Items,
    PlexWatchCounts WatchStates,
    IReadOnlyList<PlexAccountCounts> Accounts,
    PlexMarkerCounts Markers,
    PlexGroupCounts Collections,
    PlexGroupCounts Playlists,
    int SmartPlaylists,
    IReadOnlyDictionary<string, int> Posters,
    int FilesTotal,
    int FilesUnderMappedRoot)
{
    /// <summary>Writes the report as text for the admin CLI.</summary>
    /// <returns>The lines of the report.</returns>
    public string ToText()
    {
        var text = new StringBuilder();
        text.AppendLine("Plex import, dry run. Nothing was changed.");
        text.AppendLine();
        text.AppendLine("Items (Plex -> Stratos):");
        foreach (var (kind, counts) in Items.OrderBy(pair => pair.Key))
        {
            var rules = string.Join(", ", counts.ByRule.OrderBy(pair => pair.Key).Select(pair => Invariant($"{pair.Key} {pair.Value}")));
            text.AppendLine(Invariant($"  {kind,-8} {counts.Total,6}  matched {counts.Matched,6}  unmatched {counts.Unmatched,5}  ambiguous {counts.Ambiguous,3}  [{rules}]"));
        }

        text.AppendLine(Invariant($"  files under a mapped folder: {FilesUnderMappedRoot} of {FilesTotal}"));
        text.AppendLine();
        text.AppendLine("Watch state rows:");
        text.AppendLine(Invariant($"  rows {WatchStates.Rows}: with data {WatchStates.WithData}, for a matched item {WatchStates.ForMatched}, would be applied {WatchStates.WouldApply}"));
        text.AppendLine(Invariant($"  skipped: item not in the library {WatchStates.ItemUnknown}, item unmatched {WatchStates.ItemUnmatched}, account not mapped {WatchStates.AccountUnmapped}"));
        text.AppendLine(Invariant($"  among those that would be applied: watched {WatchStates.Watched}, resume positions {WatchStates.Positions}, in progress {WatchStates.InProgress}, ratings {WatchStates.Ratings}"));
        foreach (var account in Accounts.OrderBy(a => a.AccountId))
        {
            text.AppendLine(Invariant($"  account #{account.AccountId}: rows {account.Rows}, watched {account.Watched}, {(account.Mapped ? "mapped" : "not mapped")}"));
        }

        text.AppendLine();
        text.AppendLine(Invariant($"Markers: {Markers.Total} (intro {Markers.Intro}, credits {Markers.Credits}); on a matched item {Markers.OnMatched}"));
        text.AppendLine(Invariant($"Collections: {Collections.Count}, members {Collections.Members}, members matched {Collections.MembersMatched}, collections fully matched {Collections.FullyMatched}"));
        text.AppendLine(Invariant($"Playlists: fixed {Playlists.Count}, smart (built from a query, no member list) {SmartPlaylists}; members of fixed ones {Playlists.Members}, members matched {Playlists.MembersMatched}, playlists fully matched {Playlists.FullyMatched}"));
        text.AppendLine("Custom posters (items and collections): " + (Posters.Count == 0 ? "none" : string.Join(", ", Posters.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => Invariant($"{pair.Key} {pair.Value}")))));
        return text.ToString();
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Match counts of one kind of Plex item.</summary>
/// <param name="Total">How many items.</param>
/// <param name="ByRule">Matched items by the rule that matched them.</param>
/// <param name="Unmatched">Items nothing fits.</param>
/// <param name="Ambiguous">Items several Stratos items fit.</param>
public sealed record PlexKindCounts(int Total, IReadOnlyDictionary<PlexMatchRule, int> ByRule, int Unmatched, int Ambiguous)
{
    /// <summary>Gets how many items matched.</summary>
    public int Matched => ByRule.Values.Sum();
}

/// <summary>What the watch-state rows would become.</summary>
/// <param name="Rows">All rows.</param>
/// <param name="WithData">Rows with a watch count, a position or a rating.</param>
/// <param name="ForMatched">Rows with data for an item that matched.</param>
/// <param name="WouldApply">Of those, rows whose account is mapped.</param>
/// <param name="ItemUnknown">Rows with data whose guid is no film, show, season or episode of the library.</param>
/// <param name="ItemUnmatched">Rows with data for an item that did not match.</param>
/// <param name="AccountUnmapped">Rows for a matched item whose account has no profile.</param>
/// <param name="Watched">Applicable rows with a watch count above zero.</param>
/// <param name="Positions">Applicable rows with a resume position.</param>
/// <param name="InProgress">Applicable rows with a position and no finished watch.</param>
/// <param name="Ratings">Applicable rows with a star rating.</param>
public sealed record PlexWatchCounts(int Rows, int WithData, int ForMatched, int WouldApply, int ItemUnknown, int ItemUnmatched, int AccountUnmapped, int Watched, int Positions, int InProgress, int Ratings);

/// <summary>One Plex account's rows.</summary>
/// <param name="AccountId">The account's number in Plex.</param>
/// <param name="Rows">Rows with data.</param>
/// <param name="Watched">Rows with a watch count.</param>
/// <param name="Mapped">Whether the admin mapped it to a profile.</param>
public sealed record PlexAccountCounts(long AccountId, int Rows, int Watched, bool Mapped);

/// <summary>Marker counts.</summary>
/// <param name="Total">All markers.</param>
/// <param name="Intro">Intro markers.</param>
/// <param name="Credits">Credits markers.</param>
/// <param name="OnMatched">Markers on an item that matched.</param>
public sealed record PlexMarkerCounts(int Total, int Intro, int Credits, int OnMatched);

/// <summary>Counts of collections or playlists.</summary>
/// <param name="Count">How many.</param>
/// <param name="Members">Members of all.</param>
/// <param name="MembersMatched">Members that matched.</param>
/// <param name="FullyMatched">Groups all of whose members matched.</param>
public sealed record PlexGroupCounts(int Count, int Members, int MembersMatched, int FullyMatched);
