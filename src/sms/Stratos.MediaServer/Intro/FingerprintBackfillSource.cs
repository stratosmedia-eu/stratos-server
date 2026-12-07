// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Jobs.Backfill;
using Stratos.MediaServer.Configuration;
using Stratos.Sdk;

namespace Stratos.MediaServer.Intro;

/// <summary>Lets the backfill queue fingerprints for episodes that have none, when <c>fpcalc</c> is installed.</summary>
/// <param name="fpcalc">The fingerprint tool.</param>
/// <param name="options">The server options (cache folder).</param>
internal sealed class FingerprintBackfillSource(IFpcalc fpcalc, IOptions<StratosOptions> options) : IAnalysisBackfillSource
{
    /// <inheritdoc/>
    public string Name => "fingerprints";

    /// <inheritdoc/>
    public string JobKind => FingerprintJobHandler.JobKind;

    /// <inheritdoc/>
    public IReadOnlyCollection<ItemKind> ItemKinds { get; } = [ItemKind.Episode];

    /// <inheritdoc/>
    public bool IsAvailable() => fpcalc.IsAvailable();

    /// <inheritdoc/>
    public async Task<bool> HasResultAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        await IntroFingerprints.ReadAsync(IntroFingerprints.DirectoryOf(options.Value.CacheDir, itemId), cancellationToken).ConfigureAwait(false) is not null;
}
