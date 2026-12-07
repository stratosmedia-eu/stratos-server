// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Preferences;

/// <summary>A profile's shell layout (S7020): the bar at the <c>top</c> or <c>bottom</c>, the rail on the <c>left</c> or <c>right</c>.</summary>
/// <param name="Bar">The bar's edge: <c>top</c> (default) or <c>bottom</c>.</param>
/// <param name="Rail">The rail's side: <c>left</c> (default) or <c>right</c>.</param>
public sealed record ShellLayout(string Bar, string Rail)
{
    /// <summary>Gets the layout used until a profile chose another.</summary>
    public static ShellLayout Default { get; } = new("top", "left");

    /// <summary>Gets whether both values are ones the shell knows.</summary>
    public bool IsValid => Bar is "top" or "bottom" && Rail is "left" or "right";
}

/// <summary>Reads and stores a profile's shell layout in the preference store (keys <see cref="PreferenceKeys.ShellBar"/> and <see cref="PreferenceKeys.ShellRail"/>).</summary>
/// <param name="resolver">Reads the values through the defaults chain.</param>
/// <param name="writer">Stores the profile's values.</param>
public sealed class ShellLayoutService(IPreferenceResolver resolver, IPreferenceWriter writer)
{
    /// <summary>Gets the layout that applies to a profile; a missing or unknown value falls back to the default.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The layout.</returns>
    public async Task<ShellLayout> GetAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken = default)
    {
        var bar = await resolver.ResolveAsync(accountId, profileId, PreferenceKeys.ShellBar, cancellationToken).ConfigureAwait(false);
        var rail = await resolver.ResolveAsync(accountId, profileId, PreferenceKeys.ShellRail, cancellationToken).ConfigureAwait(false);
        var layout = new ShellLayout(bar?.Value ?? ShellLayout.Default.Bar, rail?.Value ?? ShellLayout.Default.Rail);
        return layout.IsValid ? layout : ShellLayout.Default;
    }

    /// <summary>Stores a layout for a profile.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="layout">A valid layout (<see cref="ShellLayout.IsValid"/>).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>false</c> when the profile is not the account's or the layout is not valid.</returns>
    public async Task<bool> SetAsync(Guid accountId, Guid profileId, ShellLayout layout, CancellationToken cancellationToken = default)
    {
        if (!layout.IsValid)
        {
            return false;
        }

        return await writer.SetProfileValueAsync(accountId, profileId, PreferenceKeys.ShellBar, layout.Bar, cancellationToken).ConfigureAwait(false)
            && await writer.SetProfileValueAsync(accountId, profileId, PreferenceKeys.ShellRail, layout.Rail, cancellationToken).ConfigureAwait(false);
    }
}
