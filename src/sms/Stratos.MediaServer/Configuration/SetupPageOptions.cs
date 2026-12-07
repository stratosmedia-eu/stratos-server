// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Configuration;

/// <summary>The <c>Stratos:Setup</c> configuration section: the landing page a scanned setup QR code opens (AUTH-08.4).</summary>
public sealed class SetupPageOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Stratos:Setup";

    /// <summary>
    /// Gets or sets a value indicating whether the setup page links to the app store page of Stratos Server Manager
    /// (<c>Stratos:Setup:StoreLinksEnabled</c>, default <c>false</c>). Off until the apps are published (REL-05): a link
    /// to a store page that does not exist yet helps nobody. The page never loads anything from the store; the link is
    /// followed only when the person taps it.
    /// </summary>
    public bool StoreLinksEnabled { get; set; }
}
