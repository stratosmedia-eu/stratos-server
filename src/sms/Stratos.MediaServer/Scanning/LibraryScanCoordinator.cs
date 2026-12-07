// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using Stratos.Core.Events;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Scanning;

/// <summary>
/// Starts library scans in the background and lets only one run per library at a time (LIB-03.4): the scan service is
/// not safe to run twice at once for one library. Keeps the outcome of the last scan of each library in memory.
/// </summary>
/// <param name="scopes">Creates the fresh DI scope each scan runs in.</param>
/// <param name="lifetime">Tells the scans to stop when the server shuts down.</param>
/// <param name="time">The clock for the finish time.</param>
/// <param name="logger">The logger for scans that fail.</param>
internal sealed partial class LibraryScanCoordinator(
    IServiceScopeFactory scopes,
    IHostApplicationLifetime lifetime,
    TimeProvider time,
    ILogger<LibraryScanCoordinator> logger) : ILibraryScanStarter
{
    private readonly ConcurrentDictionary<Guid, ScanStatusDto> _status = new();

    /// <summary>Starts a scan of a library in the background, unless one runs already.</summary>
    /// <param name="request">The library and how to scan it.</param>
    /// <returns><see cref="Result.Success()"/> when the scan was started, or <see cref="ScanErrors.AlreadyRunning"/>.</returns>
    public Result TryStart(ScanRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The entry doubles as the lock: it is set to running by the one caller that wins the swap.
        var previous = _status.GetOrAdd(request.LibraryId, new ScanStatusDto(IsRunning: false));
        if (previous.IsRunning || !_status.TryUpdate(request.LibraryId, previous with { IsRunning = true }, previous))
        {
            return ScanErrors.AlreadyRunning;
        }

        // Not tied to the request: the 202 has been sent long before the scan ends.
        _ = Task.Run(() => RunAsync(request, lifetime.ApplicationStopping), CancellationToken.None);
        return Result.Success();
    }

    /// <summary>Gets whether a library is being scanned and how the last scan ended.</summary>
    /// <param name="libraryId">The library.</param>
    /// <returns>The status; not running and without a summary when nothing was scanned since the server started.</returns>
    public ScanStatusDto GetStatus(Guid libraryId) =>
        _status.TryGetValue(libraryId, out var status) ? status : new ScanStatusDto(IsRunning: false);

    private async Task RunAsync(ScanRequest request, CancellationToken cancellationToken)
    {
        ScanStatusDto outcome;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<LibraryScanService>().ScanAsync(request, cancellationToken);
            if (result.IsFailure)
            {
                LogScanRefused(logger, request.LibraryId, result.Error.Code);

                // The service ends a refused scan without an event; the clients still hear that it did not run.
                await scope.ServiceProvider.GetRequiredService<IEventPublisher>().PublishAsync(
                    new LibraryScanProgressed(request.LibraryId, ScanPhase.Failed, 0, null, time.GetUtcNow()), CancellationToken.None);
                outcome = new ScanStatusDto(IsRunning: false, time.GetUtcNow(), LastError: result.Error.Code);
            }
            else
            {
                // One warning per entry, with the path shortened by the service (GAPS #24).
                foreach (var path in result.Value.SkippedPaths)
                {
                    LogSkippedLongPath(logger, request.LibraryId, path);
                }

                outcome = new ScanStatusDto(IsRunning: false, time.GetUtcNow(), ToDto(result.Value));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown. The service has told the clients that the scan stopped.
            outcome = new ScanStatusDto(IsRunning: false, time.GetUtcNow(), LastError: "scan.canceled");
        }
        catch (Exception exception)
        {
            // The boundary of the background task: nothing above it can catch, and the service has published Failed.
            LogScanFailed(logger, exception, request.LibraryId);
            outcome = new ScanStatusDto(IsRunning: false, time.GetUtcNow(), LastError: "scan.failed");
        }

        _status[request.LibraryId] = outcome;
    }

    private static ScanSummaryDto ToDto(ScanSummary summary) => new(
        summary.Added,
        summary.Updated,
        summary.MarkedMissing,
        summary.Returned,
        summary.Removed,
        summary.Unresolved,
        summary.OfflineRoots,
        summary.HeldBackRoots);

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "The scan of library {LibraryId} failed.")]
    private static partial void LogScanFailed(ILogger logger, Exception exception, Guid libraryId);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The scan of library {LibraryId} did not run: {Code}.")]
    private static partial void LogScanRefused(ILogger logger, Guid libraryId, string code);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Skipped an entry of library {LibraryId}: its path is longer than the storage limit ({Path}).")]
    private static partial void LogSkippedLongPath(ILogger logger, Guid libraryId, string path);
}
