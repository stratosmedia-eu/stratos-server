// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Scanning;

namespace Stratos.MediaServer.Scanning;

/// <summary>Starts a library scan in the background.</summary>
internal interface ILibraryScanStarter
{
    /// <summary>Starts the scan unless one of the same library is running already.</summary>
    /// <param name="request">The library and scan options.</param>
    /// <returns>Success when started, or <see cref="ScanErrors.AlreadyRunning"/>.</returns>
    Result TryStart(ScanRequest request);
}
