// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Store;

/// <summary>The check a store's address passes before the server ever connects to it.</summary>
public static class StoreUrls
{
    /// <summary>The longest store address, in characters.</summary>
    public const int MaxLength = 2000;

    /// <summary>Reads a store address: an absolute https URL with a host, without user name, password, or fragment.</summary>
    /// <param name="text">The address as entered.</param>
    /// <returns>The URL, or <c>null</c> when the text is not such an address.</returns>
    public static Uri? Parse(string? text) =>
        text is { Length: > 0 and <= MaxLength }
        && Uri.TryCreate(text.Trim(), UriKind.Absolute, out var url)
        && url.Scheme == Uri.UriSchemeHttps && url.Host.Length > 0 && url.UserInfo.Length == 0 && url.Fragment.Length == 0
            ? url
            : null;
}
