// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>The body of <c>POST /api/v1/libraries/{id}/scan</c>. The body may be left out: both values then have their defaults.</summary>
/// <param name="Mode">Incremental (the default) or full.</param>
/// <param name="AcceptMissing">
/// <c>true</c> to confirm after an alert that a root's files really are gone: the mass-missing guard then lets the scan
/// mark them missing instead of holding the root back.
/// </param>
public sealed record StartScanRequest(LibraryScanMode Mode = LibraryScanMode.Incremental, bool AcceptMissing = false);
