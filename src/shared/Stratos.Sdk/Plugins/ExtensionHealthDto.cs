// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Plugins;

/// <summary>The health of one extension of a plugin that is failing or in quarantine.</summary>
/// <param name="Extension">The full type name of the extension.</param>
/// <param name="State">Whether the extension is still called, in quarantine, or on its trial call.</param>
/// <param name="ConsecutiveFailures">The number of calls that failed in a row.</param>
/// <param name="QuarantinedAt">When the quarantine started (UTC); absent while the extension is still called.</param>
/// <param name="RetryAt">When the server tries the extension again (UTC); absent while it is still called.</param>
public sealed record ExtensionHealthDto(
    string Extension,
    ExtensionHealthState State,
    int ConsecutiveFailures,
    DateTimeOffset? QuarantinedAt = null,
    DateTimeOffset? RetryAt = null);
