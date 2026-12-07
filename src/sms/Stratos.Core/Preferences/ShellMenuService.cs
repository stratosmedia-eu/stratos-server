// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Results;

namespace Stratos.Core.Preferences;

/// <summary>A menu as a profile sees it, with the scope it comes from.</summary>
/// <param name="Menu">The two lists.</param>
/// <param name="Source">The scope the lists come from; <c>null</c> is the factory default.</param>
public sealed record ResolvedShellMenu(ShellMenu Menu, PreferenceScope? Source);

/// <summary>
/// Reads and stores the shell menu (CLI-UI-10) in the preference store: keys <see cref="PreferenceKeys.ShellTopItems"/> and
/// <see cref="PreferenceKeys.ShellRailItems"/>, written at the profile scope by the profile, at the account scope by an account
/// admin and at the server scope by the server admin. The narrowest scope that holds a value wins.
/// </summary>
/// <param name="resolver">Reads the values through the defaults chain.</param>
/// <param name="writer">Stores and clears the values.</param>
/// <param name="libraries">Tells which libraries exist and which a profile may see.</param>
public sealed class ShellMenuService(IPreferenceResolver resolver, IPreferenceWriter writer, ILibraryQueries libraries)
{
    /// <summary>Gets the menu that applies to a profile: its own, else the account's, else the server's, else the factory default. Libraries that are gone or hidden from the profile drop out.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The resolved menu.</returns>
    public async Task<ResolvedShellMenu> GetAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken = default)
    {
        var resolved = await ReadAsync(accountId, profileId, cancellationToken).ConfigureAwait(false);
        var visible = (await libraries.ListVisibleAsync(profileId, cancellationToken).ConfigureAwait(false)).Select(l => l.Id).ToHashSet();
        return resolved with { Menu = new ShellMenu(Visible(resolved.Menu.Top, visible), Visible(resolved.Menu.Rail, visible)) };
    }

    /// <summary>Gets the menu a new profile of the account would start with: the account's default, else the server's, else the factory default. Nothing is filtered.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The default menu.</returns>
    public Task<ResolvedShellMenu> GetDefaultAsync(Guid accountId, CancellationToken cancellationToken = default) => ReadAsync(accountId, null, cancellationToken);

    /// <summary>Gets the menu the server itself holds: the server's default, else the factory default.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The server default menu.</returns>
    public Task<ResolvedShellMenu> GetServerDefaultAsync(CancellationToken cancellationToken = default) => ReadAsync(Guid.Empty, null, cancellationToken);

    /// <summary>Stores a menu at a scope.</summary>
    /// <param name="scope">Where to store it: the profile's own, the account's default or the server's default. The caller has checked the right to write there.</param>
    /// <param name="accountId">The account of the caller.</param>
    /// <param name="profileId">The profile; required for the profile scope. At the account scope it is the caller's profile, whose visible libraries (the account's, D-13) bound what may be pinned; without it no library may be pinned there.</param>
    /// <param name="menu">The menu to store.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or the validation or not-found error.</returns>
    public async Task<Result> SetAsync(PreferenceScope scope, Guid accountId, Guid? profileId, ShellMenu menu, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(menu);
        var valid = menu.Validate();
        if (valid.IsFailure)
        {
            return valid;
        }

        // The server scope is the server admin's: every library. The profile and account scopes only take libraries the caller
        // may see, so a library id that belongs to another household is never confirmed (L1 of the 2026-10-31 audit).
        var allowed = scope == PreferenceScope.Server
            ? (await libraries.ListAsync(cancellationToken).ConfigureAwait(false)).Select(l => l.Id).ToHashSet()
            : (await libraries.ListVisibleAsync(profileId ?? Guid.Empty, cancellationToken).ConfigureAwait(false)).Select(l => l.Id).ToHashSet();
        foreach (var entry in menu.Top.Concat(menu.Rail))
        {
            if (ShellMenu.TryGetLibraryId(entry, out var libraryId) && !allowed.Contains(libraryId))
            {
                return ShellMenuErrors.LibraryNotAvailable(entry);
            }
        }

        var top = ToJson(menu.Top);
        var rail = ToJson(menu.Rail);
        switch (scope)
        {
            case PreferenceScope.Profile:
                if (profileId is not { } profile
                    || !await writer.SetProfileValueAsync(accountId, profile, PreferenceKeys.ShellTopItems, top, cancellationToken).ConfigureAwait(false)
                    || !await writer.SetProfileValueAsync(accountId, profile, PreferenceKeys.ShellRailItems, rail, cancellationToken).ConfigureAwait(false))
                {
                    return ShellMenuErrors.NotFound;
                }

                break;
            case PreferenceScope.Account:
                if (!await writer.SetAccountValueAsync(accountId, PreferenceKeys.ShellTopItems, top, cancellationToken).ConfigureAwait(false)
                    || !await writer.SetAccountValueAsync(accountId, PreferenceKeys.ShellRailItems, rail, cancellationToken).ConfigureAwait(false))
                {
                    return ShellMenuErrors.NotFound;
                }

                break;
            default:
                await writer.SetServerValueAsync(PreferenceKeys.ShellTopItems, top, cancellationToken).ConfigureAwait(false);
                await writer.SetServerValueAsync(PreferenceKeys.ShellRailItems, rail, cancellationToken).ConfigureAwait(false);
                break;
        }

        return Result.Success();
    }

    /// <summary>Removes the menu stored at a scope, so the next scope's menu applies again.</summary>
    /// <param name="scope">The scope to reset.</param>
    /// <param name="accountId">The account of the caller.</param>
    /// <param name="profileId">The profile; required for the profile scope.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the menu is reset.</returns>
    public async Task ResetAsync(PreferenceScope scope, Guid accountId, Guid? profileId, CancellationToken cancellationToken = default)
    {
        await writer.ClearValueAsync(scope, accountId, profileId, PreferenceKeys.ShellTopItems, cancellationToken).ConfigureAwait(false);
        await writer.ClearValueAsync(scope, accountId, profileId, PreferenceKeys.ShellRailItems, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ResolvedShellMenu> ReadAsync(Guid accountId, Guid? profileId, CancellationToken cancellationToken)
    {
        var top = await resolver.ResolveAsync(accountId, profileId, PreferenceKeys.ShellTopItems, cancellationToken).ConfigureAwait(false);
        var rail = await resolver.ResolveAsync(accountId, profileId, PreferenceKeys.ShellRailItems, cancellationToken).ConfigureAwait(false);
        if (top is null || rail is null || top.Scope != rail.Scope
            || FromJson(top.Value) is not { } topItems || FromJson(rail.Value) is not { } railItems)
        {
            return new ResolvedShellMenu(ShellMenu.Factory, null);
        }

        var menu = new ShellMenu(topItems, railItems);
        return menu.Validate().IsSuccess ? new ResolvedShellMenu(menu, top.Scope) : new ResolvedShellMenu(ShellMenu.Factory, null);
    }

    private static string[] Visible(IReadOnlyList<string> entries, HashSet<Guid> visible) =>
        [.. entries.Where(entry => !ShellMenu.TryGetLibraryId(entry, out var id) || visible.Contains(id))];

    private static string ToJson(IReadOnlyList<string> entries) => "[" + string.Join(',', entries.Select(entry => JsonSerializer.Serialize(entry))) + "]";

    private static string[]? FromJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Array && document.RootElement.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String)
                ? [.. document.RootElement.EnumerateArray().Select(e => e.GetString()!)]
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
