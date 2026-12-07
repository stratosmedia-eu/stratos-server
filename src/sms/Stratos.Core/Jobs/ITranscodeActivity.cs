// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Jobs;

/// <summary>Tells the job queue whether playback is transcoding now, so that analysis waits (TRK-01.2).</summary>
public interface ITranscodeActivity
{
    /// <summary>Gets how many transcoding playback sessions are open now.</summary>
    int ActiveTranscodes { get; }
}
