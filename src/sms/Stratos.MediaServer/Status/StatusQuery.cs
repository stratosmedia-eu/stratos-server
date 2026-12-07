// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Items;
using Stratos.Core.Jobs;
using Stratos.Core.Server;
using Stratos.MediaServer.ServerInfo;
using Stratos.MediaServer.Streaming.Hls;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Server;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Status;

/// <summary>The status read model (ADM-04, D-30): one query service, read side only; the endpoint and the page both use it.</summary>
internal sealed class StatusQuery(
    HlsSessionManager sessions,
    IBackgroundJobStore jobs,
    OutsideServicesQuery services,
    IServerDescription server,
    IMediaItemRepository itemRepository,
    IAccountRepository accounts,
    TimeProvider time,
    IOptions<StratosOptions> options)
{
    private const int MaxListedJobs = 50;
    private readonly long _started = time.GetTimestamp();

    /// <summary>Reads the status.</summary>
    /// <param name="includeDetails">Whether to name streams and jobs (server admins only).</param>
    /// <param name="includeNames">
    /// Whether the streams carry the title and the profile's name. Only the administration port asks for it, where the
    /// caller is on the home network and a second factor rules the remote case (SECREVIEW L3, D-37).
    /// </param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The counts, and the details when asked for.</returns>
    public async Task<ServerStatusDto> GetAsync(bool includeDetails, bool includeNames, CancellationToken cancellationToken)
    {
        var streams = sessions.ListAll();
        var one = new PageRequest(PageRequest.FirstPage, 1);
        var (_, running) = await jobs.ListAsync(BackgroundJobState.Running, one, cancellationToken).ConfigureAwait(false);
        var (_, queued) = await jobs.ListAsync(BackgroundJobState.Queued, one, cancellationToken).ConfigureAwait(false);
        var (_, failed) = await jobs.ListAsync(BackgroundJobState.Failed, one, cancellationToken).ConfigureAwait(false);
        var on = services.Get().Where(each => each.Enabled).Select(each => each.Key).ToArray();
        var counts = new StatusCountsDto(streams.Count, streams.Count(each => each.Decision.Method == PlayMethod.Transcode), running, queued, failed, on.Length);
        if (!includeDetails)
        {
            return new ServerStatusDto(counts);
        }

        var active = new List<StatusJobDto>();
        foreach (var state in new[] { BackgroundJobState.Running, BackgroundJobState.Queued })
        {
            var (list, _) = await jobs.ListAsync(state, new PageRequest(PageRequest.FirstPage, MaxListedJobs), cancellationToken).ConfigureAwait(false);
            active.AddRange(list.Select(job => new StatusJobDto(job.Kind, job.State)));
        }

        var named = new List<StatusStreamDto>();
        foreach (var each in streams)
        {
            if (!includeNames)
            {
                named.Add(new StatusStreamDto(each.ItemId, each.Decision.Method, each.Decision.Reasons));
                continue;
            }

            var title = (await itemRepository.GetByIdAsync(each.ItemId, cancellationToken).ConfigureAwait(false))?.Title;
            var account = await accounts.GetByProfileIdAsync(each.ProfileId, cancellationToken).ConfigureAwait(false);
            var profile = account?.Profiles.FirstOrDefault(candidate => candidate.Id == each.ProfileId)?.Name;
            named.Add(new StatusStreamDto(each.ItemId, each.Decision.Method, each.Decision.Reasons, title, profile));
        }

        return new ServerStatusDto(
            counts,
            new ServerStatusDetailsDto(
                server.Version,
                (long)time.GetElapsedTime(_started).TotalMilliseconds,
                named,
                active,
                on,
                GetFreeBytes(options.Value.DataDir),
                GetFreeBytes(options.Value.CacheDir)));
    }

    /// <summary>Gets available bytes on the volume containing a directory, or <see langword="null"/> when unavailable.</summary>
    /// <param name="path">The directory.</param>
    /// <returns>The available bytes, or <see langword="null"/> when the volume cannot be read.</returns>
    internal static long? GetFreeBytes(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            var fullPath = Path.GetFullPath(path);
            var root = Path.GetPathRoot(fullPath);
            var drive = DriveInfo.GetDrives().FirstOrDefault(each => each.Name.Equals(root, StringComparison.OrdinalIgnoreCase));
            return drive is { IsReady: true } ? drive.AvailableFreeSpace : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
