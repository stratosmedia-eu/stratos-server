// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Preferences;

/// <summary>A profile's subtitle look (SUB-05.3): a text size and a style preset. The colours of a preset are the player's skin data, not stored.</summary>
/// <param name="Size">The size: <c>small</c>, <c>medium</c> (default) or <c>large</c>.</param>
/// <param name="Style">The preset: <c>shadow</c> (default), <c>box</c>, <c>contrast</c> or <c>inverse</c>.</param>
public sealed record SubtitleStyle(string Size, string Style)
{
    /// <summary>Gets the look used until a profile chose another.</summary>
    public static SubtitleStyle Default { get; } = new("medium", "shadow");

    /// <summary>Gets whether both values are ones the players know.</summary>
    public bool IsValid => Size is "small" or "medium" or "large" && Style is "shadow" or "box" or "contrast" or "inverse";
}

/// <summary>Reads and stores a profile's subtitle look in the preference store (keys <see cref="PreferenceKeys.SubtitleSize"/> and <see cref="PreferenceKeys.SubtitleStyle"/>).</summary>
/// <param name="resolver">Reads the values through the defaults chain.</param>
/// <param name="writer">Stores the profile's values.</param>
public sealed class SubtitleStyleService(IPreferenceResolver resolver, IPreferenceWriter writer)
{
    /// <summary>Gets the look that applies to a profile; a missing or unknown value falls back to the default.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The look.</returns>
    public async Task<SubtitleStyle> GetAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken = default)
    {
        var size = await resolver.ResolveAsync(accountId, profileId, PreferenceKeys.SubtitleSize, cancellationToken).ConfigureAwait(false);
        var style = await resolver.ResolveAsync(accountId, profileId, PreferenceKeys.SubtitleStyle, cancellationToken).ConfigureAwait(false);
        var look = new SubtitleStyle(size?.Value ?? SubtitleStyle.Default.Size, style?.Value ?? SubtitleStyle.Default.Style);
        return look.IsValid ? look : SubtitleStyle.Default;
    }

    /// <summary>Stores a look for a profile.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="look">A valid look (<see cref="SubtitleStyle.IsValid"/>).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>false</c> when the profile is not the account's or the look is not valid.</returns>
    public async Task<bool> SetAsync(Guid accountId, Guid profileId, SubtitleStyle look, CancellationToken cancellationToken = default)
    {
        if (!look.IsValid)
        {
            return false;
        }

        return await writer.SetProfileValueAsync(accountId, profileId, PreferenceKeys.SubtitleSize, look.Size, cancellationToken).ConfigureAwait(false)
            && await writer.SetProfileValueAsync(accountId, profileId, PreferenceKeys.SubtitleStyle, look.Style, cancellationToken).ConfigureAwait(false);
    }
}
