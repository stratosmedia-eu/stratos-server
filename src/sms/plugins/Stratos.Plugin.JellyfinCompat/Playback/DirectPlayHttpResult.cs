// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Stratos.Core.Streaming;

namespace Stratos.Plugin.JellyfinCompat.Playback;

/// <summary>
/// Sends a <see cref="DirectPlayFile"/> to a Jellyfin app with HTTP range requests (206, <c>Content-Range</c>,
/// <c>Accept-Ranges: bytes</c>, <c>HEAD</c> without a body): a local file through the web server's file sending, any other
/// through the storage provider's stream (STR-01).
/// </summary>
/// <param name="file">The file; this result disposes it.</param>
/// <param name="itemId">The item, for the log.</param>
/// <param name="logger">The log.</param>
/// <remarks>The native endpoint has the same few lines in the host; a plugin cannot reference the host.</remarks>
internal sealed partial class DirectPlayHttpResult(DirectPlayFile file, Guid itemId, ILogger logger) : IResult
{
    /// <inheritdoc/>
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        await using (file)
        {
            var inner = file.PhysicalPath is { } path
                ? Results.File(path, file.ContentType, lastModified: file.LastModified, enableRangeProcessing: true)
                : Results.Stream(file.Stream!, file.ContentType, lastModified: file.LastModified, enableRangeProcessing: true);
            try
            {
                await inner.ExecuteAsync(httpContext);
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException && httpContext.RequestAborted.IsCancellationRequested)
            {
                // Players close the connection whenever they seek or stop; nothing went wrong.
            }
            catch (IOException exception)
            {
                // The root went away while the file was being read (D-11: an infrastructure failure, not a result).
                LogReadFailed(logger, itemId, exception);
                httpContext.Abort();
            }
        }
    }

    [LoggerMessage(EventId = 4110, Level = LogLevel.Warning, Message = "Reading the file of item {ItemId} for a Jellyfin app failed; the connection was closed.")]
    private static partial void LogReadFailed(ILogger logger, Guid itemId, Exception exception);
}
