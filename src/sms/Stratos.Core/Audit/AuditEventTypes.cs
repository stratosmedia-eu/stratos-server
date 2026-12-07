// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>
/// The fixed catalogue of audit event types (D-33, AUDIT-R1 §4.1): dotted lower-case names. An entry with a name outside
/// this list is refused, so the trail cannot fill with free text. The hooks that write most of them come with AUD-03 and AUD-05.
/// </summary>
public static class AuditEventTypes
{
    /// <summary>The server's ownership moved to another account (SSM-08.3).</summary>
    public const string OwnershipTransferred = "account.ownership.transferred";

    /// <summary>A sign-in succeeded.</summary>
    public const string SignInSucceeded = "auth.signin.succeeded";

    /// <summary>A sign-in failed (the only event that keeps the full source address).</summary>
    public const string SignInFailed = "auth.signin.failed";

    /// <summary>An account was locked after failed sign-ins.</summary>
    public const string SignInLockedOut = "auth.signin.lockedout";

    /// <summary>A profile signed out.</summary>
    public const string SignOut = "auth.signout";

    /// <summary>A refresh token was issued.</summary>
    public const string RefreshTokenIssued = "auth.refresh.issued";

    /// <summary>A refresh token was rejected.</summary>
    public const string RefreshTokenRejected = "auth.refresh.rejected";

    /// <summary>A refresh token was revoked.</summary>
    public const string RefreshTokenRevoked = "auth.refresh.revoked";

    /// <summary>A server admin used the administration from outside the home network, the first time in a sign-in (D-37).</summary>
    public const string RemoteAdminSignIn = "admin.remote.signin";

    /// <summary>An admin ended sign-ins.</summary>
    public const string SessionRevokedByAdmin = "auth.session.revoked";

    /// <summary>A password was changed or reset.</summary>
    public const string PasswordChanged = "auth.password.changed";

    /// <summary>A profile PIN was set, changed, or failed.</summary>
    public const string PinChanged = "auth.pin.changed";

    /// <summary>An account was created.</summary>
    public const string AccountCreated = "account.created";

    /// <summary>An account was changed (disabled, enabled, role granted or revoked).</summary>
    public const string AccountUpdated = "account.updated";

    /// <summary>An account was deleted.</summary>
    public const string AccountDeleted = "account.deleted";

    /// <summary>A profile was created.</summary>
    public const string ProfileCreated = "profile.created";

    /// <summary>A profile was changed.</summary>
    public const string ProfileUpdated = "profile.updated";

    /// <summary>A profile was deleted.</summary>
    public const string ProfileDeleted = "profile.deleted";

    /// <summary>Library access or rating groups changed.</summary>
    public const string AccessChanged = "access.changed";

    /// <summary>A library was created, changed, or deleted.</summary>
    public const string LibraryChanged = "library.changed";

    /// <summary>A storage root was added, removed, went offline, or had its credential reference changed.</summary>
    public const string StorageRootChanged = "storage.root.changed";

    /// <summary>A server setting changed.</summary>
    public const string SettingChanged = "settings.changed";

    /// <summary>An outside service was switched on or off (D-25).</summary>
    public const string OutsideServiceSwitched = "settings.outsideservice.switched";

    /// <summary>A plugin was installed, enabled, or disabled.</summary>
    public const string PluginChanged = "plugin.changed";

    /// <summary>An invite was created.</summary>
    public const string InviteCreated = "invite.created";

    /// <summary>An invite was redeemed.</summary>
    public const string InviteRedeemed = "invite.redeemed";

    /// <summary>An invite was revoked.</summary>
    public const string InviteRevoked = "invite.revoked";

    /// <summary>An identity-key event (generated, loaded, failed).</summary>
    public const string IdentityKeyEvent = "identity.key";

    /// <summary>An admin command-line command ran.</summary>
    public const string CliCommand = "cli.command";

    /// <summary>A GDPR export was requested.</summary>
    public const string GdprExportRequested = "gdpr.export.requested";

    /// <summary>A GDPR export completed.</summary>
    public const string GdprExportCompleted = "gdpr.export.completed";

    /// <summary>A GDPR erasure was requested.</summary>
    public const string GdprErasureRequested = "gdpr.erasure.requested";

    /// <summary>A GDPR erasure completed.</summary>
    public const string GdprErasureCompleted = "gdpr.erasure.completed";

    /// <summary>The server started.</summary>
    public const string ServerStarted = "server.started";

    /// <summary>The server stopped.</summary>
    public const string ServerStopped = "server.stopped";

    /// <summary>The retention job removed entries.</summary>
    public const string RetentionPurged = "audit.retention.purged";

    /// <summary>The chain was verified.</summary>
    public const string VerifyRun = "audit.verify.run";

    /// <summary>
    /// Personal fields of an entry were rewritten (erasure, AUD-06); the details name the entry and the hashes of its content
    /// before and after (owner's rule R3, <see cref="AuditRedaction"/>).
    /// </summary>
    public const string Redacted = "audit.redacted";

    /// <summary>An admin looked at the trail.</summary>
    public const string View = "audit.view";

    /// <summary>An admin exported the trail.</summary>
    public const string Export = "audit.export";

    /// <summary>The extended trail was switched on or off.</summary>
    public const string ExtendedSwitched = "audit.extended.switched";

    /// <summary>An admin viewed another profile's data (metadata only).</summary>
    public const string AdminViewedProfileData = "admin.view.profile";

    /// <summary>A request was refused for lack of permission (rate-limited per source).</summary>
    public const string AuthorizationDenied = "authz.denied";

    /// <summary>A request failed input validation (rate-limited per source).</summary>
    public const string ValidationFailed = "validation.failed";

    /// <summary>Extended: a file was uploaded, renamed, moved, or deleted through the API.</summary>
    public const string FileOperation = "file.operation";

    /// <summary>Extended: an item was downloaded (item ID only, never linked to a profile). Has the shortest retention.</summary>
    public const string ItemDownloaded = "item.downloaded";

    /// <summary>Extended: an admin viewed the detail of another profile's content.</summary>
    public const string AdminViewedContentDetail = "admin.view.content";

    /// <summary>Extended: a bulk admin operation.</summary>
    public const string BulkOperation = "admin.bulk";

    private static readonly HashSet<string> _known = new(StringComparer.Ordinal)
    {
        SignInSucceeded, SignInFailed, SignInLockedOut, SignOut, RefreshTokenIssued, RefreshTokenRejected, RefreshTokenRevoked, RemoteAdminSignIn,
        SessionRevokedByAdmin, PasswordChanged, PinChanged, AccountCreated, AccountUpdated, AccountDeleted, ProfileCreated,
        ProfileUpdated, ProfileDeleted, AccessChanged, LibraryChanged, StorageRootChanged, SettingChanged, OutsideServiceSwitched,
        PluginChanged, InviteCreated, InviteRedeemed, InviteRevoked, IdentityKeyEvent, CliCommand, GdprExportRequested,
        GdprExportCompleted, GdprErasureRequested, GdprErasureCompleted, ServerStarted, ServerStopped, RetentionPurged, VerifyRun,
        Redacted, View, Export, ExtendedSwitched, AdminViewedProfileData, AuthorizationDenied, ValidationFailed, FileOperation,
        ItemDownloaded, AdminViewedContentDetail, BulkOperation,
    };

    /// <summary>Tells whether a name is in the catalogue.</summary>
    /// <param name="eventType">The name.</param>
    /// <returns><c>true</c> when it is.</returns>
    public static bool IsKnown(string? eventType) => eventType is not null && _known.Contains(eventType);
}
