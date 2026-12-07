// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Net;
using Stratos.Core.Playback;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Progress;

namespace Stratos.MediaServer.Realtime;

/// <summary>
/// The realtime hub at <see cref="Path"/>. The server pushes events through <c>IHubContext&lt;StratosHub, IStratosClient&gt;</c>.
/// </summary>
/// <remarks>
/// Needs the access token of a signed-in profile (<see cref="AuthPolicies.Viewer"/>): none is refused with 401 at
/// negotiate, a token without a profile with 403, as on <c>/api/v1</c>. On connect the connection joins the groups of
/// <see cref="HubGroups"/>, from the same library visibility the REST list uses. Access is read once, at connect. When the
/// account's access changes (library access, a rating group, a deleted profile or account: <c>AccountAccessChanged</c>),
/// the server ends the account's open connections and the client reconnects with the new access (GAPS #66). A library made
/// later and the end of the sign-in reach an open connection only when it reconnects or its token expires (server admins
/// always get every library). <c>ReportProgress</c> (PROG-01) is the same call as <c>POST /api/v1/accounts/me/progress</c>;
/// <c>SetPlaybackState</c> is not built yet. Every connection also joins the group of its profile, which gets the
/// <c>PlaybackSync</c> of the profile's other devices.
/// </remarks>
/// <param name="libraries">The library queries, for the libraries the profile may see.</param>
/// <param name="progress">Takes the progress reports.</param>
/// <param name="adminNetwork">The administration port's rule, for the group of administration events.</param>
/// <param name="connections">The open connections, ended when their account's access changes (GAPS #66).</param>
[Authorize(Policy = AuthPolicies.Viewer)]
internal sealed class StratosHub(ILibraryQueries libraries, ReportProgressHandler progress, IAdminNetworkRule adminNetwork, HubConnectionTracker connections) : Hub<IStratosClient>
{
    /// <summary>The path the hub is mapped at.</summary>
    public const string Path = "/hubs/stratos";

    /// <inheritdoc/>
    public override async Task OnConnectedAsync()
    {
        connections.Add(Context);
        await JoinGroupsAsync(Context.ConnectionId, Context.User!, Context.ConnectionAborted).ConfigureAwait(false);
        await base.OnConnectedAsync().ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Remove(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }

    /// <summary>A client reports where the connection's profile is in an item (PROG-01.1).</summary>
    /// <param name="report">The item, the position in milliseconds, and whether playback is paused.</param>
    /// <returns>A task that completes when the report is handled.</returns>
    /// <exception cref="HubException">Thrown with the error code when the report is refused (unknown item, negative position).</exception>
    public async Task ReportProgress(ProgressReport report)
    {
        if (!Guid.TryParse(Context.User?.FindFirstValue(StratosClaims.Profile), out var profileId))
        {
            throw new HubException("The token has no valid profile.");
        }

        var result = await progress.HandleAsync(profileId, report, Context.ConnectionAborted).ConfigureAwait(false);
        if (result.IsFailure)
        {
            throw new HubException(result.Error.Code);
        }
    }

    /// <summary>Adds a connection to the groups its user may receive.</summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="user">The user of the connection, with the profile claim.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the connection is in its groups.</returns>
    private async Task JoinGroupsAsync(string connectionId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // The policy guarantees the claim, but a malformed value must not become a group of everything.
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId))
        {
            throw new HubException("The token has no valid profile.");
        }

        await Groups.AddToGroupAsync(connectionId, HubGroups.Profile(profileId), cancellationToken).ConfigureAwait(false);
        var isServerAdmin = user.HasClaim(StratosClaims.Role, "serverAdmin");
        if (isServerAdmin)
        {
            await Groups.AddToGroupAsync(connectionId, HubGroups.Admins, cancellationToken).ConfigureAwait(false);

            // Administration events only to where administration is allowed (D-37): the hub is on the media port.
            var http = Context.GetHttpContext();
            if (adminNetwork.IsAdminNetwork(http is null ? CallerOrigin.Unknown : RequestOrigin.GetCaller(http)))
            {
                await Groups.AddToGroupAsync(connectionId, HubGroups.AdminEvents, cancellationToken).ConfigureAwait(false);
            }
        }

        foreach (var library in await libraries.ListVisibleAsync(profileId, cancellationToken).ConfigureAwait(false))
        {
            // An admin gets every other library's events through the admin group, and would get them twice in both groups.
            // Home videos are private, so their item events go to the library's group alone (SEC-R5, I1).
            if (!isServerAdmin || library.Content == LibraryContent.HomeVideos)
            {
                await Groups.AddToGroupAsync(connectionId, HubGroups.Library(library.Id), cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
