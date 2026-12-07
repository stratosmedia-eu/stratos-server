// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Preferences;

/// <summary>The two ordered lists of the shell (CLI-UI-10): what the top bar shows and what the side rail shows.</summary>
/// <param name="Top">The top bar's entry ids, in order.</param>
/// <param name="Rail">The side rail's entry ids, in order.</param>
public sealed record ShellMenu(IReadOnlyList<string> Top, IReadOnlyList<string> Rail)
{
    /// <summary>The entry that leads home; always present.</summary>
    public const string Home = "home";

    /// <summary>The entry that leads to the profile's settings; always present.</summary>
    public const string Settings = "settings";

    /// <summary>The prefix of a pinned library's entry: <c>library:{id}</c>.</summary>
    public const string LibraryPrefix = "library:";

    /// <summary>The most entries the two lists hold together.</summary>
    public const int MaxEntries = 40;

    private static readonly string[] FixedIds = [Home, "search", "libraries", "collections", "downloads", "notifications", Settings];

    /// <summary>Gets the menu the shell shows until somebody chose another: the shell as it was before pins.</summary>
    public static ShellMenu Factory { get; } = new(["search"], [Home, "libraries", Settings]);

    /// <summary>Reads the library id of an entry.</summary>
    /// <param name="entry">An entry id.</param>
    /// <param name="libraryId">The library, when the entry is <c>library:{id}</c>.</param>
    /// <returns><c>true</c> for a well-formed library entry.</returns>
    public static bool TryGetLibraryId(string entry, out Guid libraryId)
    {
        libraryId = Guid.Empty;
        return entry.StartsWith(LibraryPrefix, StringComparison.Ordinal) && Guid.TryParseExact(entry.AsSpan(LibraryPrefix.Length), "D", out libraryId);
    }

    /// <summary>Checks the shape of the menu: known ids, no duplicates across both lists, Home and Settings present.</summary>
    /// <returns>Success, or a validation error naming the problem.</returns>
    public Result Validate()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in Top.Concat(Rail))
        {
            if (!Array.Exists(FixedIds, id => id == entry) && !TryGetLibraryId(entry, out _))
            {
                return ShellMenuErrors.UnknownEntry(entry);
            }

            if (!seen.Add(entry))
            {
                return ShellMenuErrors.Duplicate(entry);
            }
        }

        if (seen.Count > MaxEntries)
        {
            return ShellMenuErrors.TooMany;
        }

        return seen.Contains(Home) && seen.Contains(Settings) ? Result.Success() : ShellMenuErrors.MissingRequired;
    }
}

/// <summary>The errors of the shell menu. Codes start with <c>shellMenu.</c>.</summary>
public static class ShellMenuErrors
{
    /// <summary>Gets the error for an entry id the shell does not know.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The error.</returns>
    public static Error UnknownEntry(string entry) => Error.Validation("shellMenu.unknownEntry", $"'{Shorten(entry)}' is not a menu entry.");

    /// <summary>Gets the error for an entry that appears twice.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The error.</returns>
    public static Error Duplicate(string entry) => Error.Validation("shellMenu.duplicate", $"'{Shorten(entry)}' is in the menu twice; an entry is in one list only.");

    /// <summary>Gets the error for a menu with too many entries.</summary>
    public static Error TooMany { get; } = Error.Validation("shellMenu.tooMany", $"The menu holds at most {ShellMenu.MaxEntries} entries.");

    /// <summary>Gets the error for a menu without Home or Settings.</summary>
    public static Error MissingRequired { get; } = Error.Validation("shellMenu.missingRequired", "Home and Settings are always in the menu, in the top bar or the rail.");

    /// <summary>Gets the error for a pinned library that does not exist or that the profile may not see.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The error.</returns>
    public static Error LibraryNotAvailable(string entry) => Error.Validation("shellMenu.libraryNotAvailable", $"'{Shorten(entry)}' is not a library that can be pinned here.");

    /// <summary>The most characters of an entry that an error repeats back; the longest real entry, <c>library:{guid}</c>, has 44.</summary>
    public const int MaxEchoedLength = 64;

    /// <summary>Gets the error for a profile or account that does not exist.</summary>
    public static Error NotFound { get; } = Error.NotFound("shellMenu.notFound", "No such profile or account.");

    /// <summary>Cuts an entry from the client to <see cref="MaxEchoedLength"/> characters before it goes into a message.</summary>
    private static string Shorten(string entry) => entry.Length <= MaxEchoedLength ? entry : entry[..MaxEchoedLength] + "…";
}
