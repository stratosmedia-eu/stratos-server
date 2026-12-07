// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Audit;
using Stratos.Core.Auth;
using Stratos.Core.Auth.DeviceSignIns;
using Stratos.Core.Auth.DeviceSignIns.Commands;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Auth.SignIns.Commands;
using Stratos.Core.Collections;
using Stratos.Core.Collections.Commands;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Invites.Commands;
using Stratos.Core.Libraries.Commands;
using Stratos.Core.Playback;
using Stratos.Core.Plugins;
using Stratos.Core.Scanning;
using Stratos.Core.Setup.Commands;
using Stratos.Core.Storage.Commands;
using Stratos.Core.Streaming.Sessions;

namespace Stratos.Core;

/// <summary>Registers the services of the domain layer.</summary>
public static class CoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers the clock, the ID generator, the domain event publisher, and the safe extension invoker.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description>
    /// <see cref="TimeProvider"/> (the system clock) and <see cref="IIdGenerator"/> are singletons. Both are
    /// only added when nothing is registered yet, so a test host can put its own clock in first.
    /// </description></item>
    /// <item><description>
    /// <see cref="IEventPublisher"/> is <b>scoped</b>: it resolves its subscribers from the scope of the
    /// command that publishes, so a subscriber can use scoped services such as a database connection.
    /// </description></item>
    /// <item><description>
    /// The host must register an <see cref="IEventFailureLog"/>; Core has no logging of its own.
    /// </description></item>
    /// <item><description>
    /// <see cref="SafeExtensionInvoker"/> is a <b>singleton</b>, because it holds the circuit breakers; it
    /// is also registered as <see cref="IExtensionInvoker"/> and <see cref="IExtensionQuarantine"/>. Its
    /// <see cref="ExtensionInvokerOptions"/> default to the values of the record unless the host registered
    /// its own first. The host must register an <see cref="IExtensionFailureLog"/> for it as well.
    /// </description></item>
    /// <item><description>
    /// The use-case handlers (<see cref="TestStorageHandler"/>, <see cref="CompleteSetupHandler"/>, and those of <c>Accounts/Commands</c>) are scoped. The storage providers they use
    /// are registered by the storage project.
    /// </description></item>
    /// </list>
    /// Subscribers are registered by their features as <see cref="IEventSubscriber{TEvent}"/> and run in
    /// registration order.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(PasswordPolicy.Default);
        services.TryAddSingleton<IIdGenerator, UuidV7Generator>();
        services.TryAddSingleton(AuditRetentionPolicy.Default);
        services.TryAddSingleton<IAuditWriter, AuditWriter>();
        services.TryAddSingleton<AuditRetention>();
        services.TryAddSingleton<AuditCheckpointWriter>();
        services.TryAddSingleton<AuditVerifier>();
        services.TryAddSingleton(new ProgressOptions());
        services.TryAddSingleton<ProgressWriteGate>();
        services.TryAddSingleton<PlayActivityRecorder>();
        services.TryAddScoped<IEventPublisher, EventPublisher>();
        services.TryAddSingleton(new ExtensionInvokerOptions());
        services.TryAddSingleton(new LibraryScanOptions());
        services.TryAddScoped<ScanPipeline>();
        services.TryAddScoped<LibraryScanService>();
        services.TryAddSingleton<SafeExtensionInvoker>();
        services.TryAddSingleton<IExtensionInvoker>(provider => provider.GetRequiredService<SafeExtensionInvoker>());
        services.TryAddSingleton<IExtensionQuarantine>(provider => provider.GetRequiredService<SafeExtensionInvoker>());
        services.TryAddSingleton<MetadataRefreshRequests>();
        services.TryAddScoped<Items.Commands.RefreshItemHandler>();
        services.TryAddScoped<TestStorageHandler>();
        services.TryAddScoped<CompleteSetupHandler>();
        services.TryAddScoped<Preferences.ShellLayoutService>();
        services.TryAddScoped<Preferences.SubtitleStyleService>();
        services.TryAddScoped<Preferences.ShellMenuService>();
        services.TryAddScoped<CreateAccountHandler>();
        services.TryAddScoped<UpdateAccountHandler>();
        services.TryAddScoped<DeleteAccountHandler>();
        services.TryAddScoped<TransferOwnershipHandler>();
        services.TryAddScoped<SetOwnerHandler>();
        services.TryAddScoped<ChangePasswordHandler>();
        services.TryAddScoped<ResetPasswordHandler>();
        services.TryAddScoped<Accounts.ProfileLimitSetting>();
        services.TryAddScoped<CreateProfileHandler>();
        services.TryAddScoped<UpdateProfileHandler>();
        services.TryAddScoped<SetProfileAvatarHandler>();
        services.TryAddScoped<DeleteProfileHandler>();
        services.TryAddScoped<SetLibraryAccessHandler>();
        services.TryAddScoped<RatingGroups.Commands.SaveRatingGroupHandler>();
        services.TryAddScoped<RatingGroups.Commands.RatingGroupMembershipHandler>();
        services.TryAddScoped<ReportProgressHandler>();
        services.TryAddScoped<SetPlayedHandler>();
        services.TryAddScoped<HideFromContinueHandler>();
        services.TryAddScoped<Stratos.Core.Favorites.SetFavoriteHandler>();
        services.TryAddScoped<Stratos.Core.ProfileRatings.SetProfileRatingHandler>();
        services.TryAddScoped<Stratos.Core.Storage.Queries.StoragePlacesHandler>();
        services.TryAddScoped<Stratos.Core.People.Queries.PersonDetailHandler>();
        services.TryAddScoped<Stratos.Core.People.Queries.PersonCreditsHandler>();
        services.TryAddScoped<Stratos.Core.Watchlist.Commands.WatchlistHandler>();
        services.TryAddScoped<GetItemProgressHandler>();
        services.TryAddScoped<CreateLibraryHandler>();
        services.TryAddScoped<UpdateLibraryHandler>();
        services.TryAddScoped<SetLibrarySharesHandler>();
        services.TryAddScoped<DeleteLibraryHandler>();
        services.TryAddSingleton<PinAttempts>();
        services.TryAddSingleton<RevokedSignIns>();
        services.TryAddScoped<ProfileSignIns>();
        services.TryAddSingleton<SignInThrottle>();
        services.TryAddSingleton(new RemoteSignInOptions());
        services.TryAddScoped<SignInHandler>();
        services.TryAddScoped<RefreshHandler>();
        services.TryAddScoped<SignOutHandler>();
        services.TryAddScoped<SwitchProfileHandler>();
        services.TryAddScoped<IssueStartProfileTokenHandler>();
        services.TryAddScoped<ClearStartProfileTokenHandler>();
        services.TryAddScoped<CompatSignInHandler>();
        services.TryAddSingleton<DeviceSignInRequests>();
        services.TryAddSingleton<Auth.SecondFactors.SecondFactorAttempts>();
        services.TryAddScoped<StartDeviceSignInHandler>();
        services.TryAddScoped<ApproveDeviceSignInHandler>();
        services.TryAddScoped<PollDeviceSignInHandler>();
        services.TryAddScoped<CompatTokenValidator>();
        services.TryAddScoped<SetProfilePinHandler>();
        services.TryAddScoped<SetFirstProfilePinHandler>();
        services.TryAddScoped<VerifyProfilePinHandler>();
        services.TryAddScoped<UnlockProfilePinHandler>();
        services.TryAddScoped<CreateInviteHandler>();
        services.TryAddScoped<RevokeInviteHandler>();
        services.TryAddScoped<CreateCollectionHandler>();
        services.TryAddScoped<UpdateCollectionHandler>();
        services.TryAddScoped<SetCollectionImageHandler>();
        services.TryAddScoped<RemoveCollectionImageHandler>();
        services.TryAddScoped<DeleteCollectionHandler>();
        services.TryAddScoped<AddCollectionItemsHandler>();
        services.TryAddScoped<RemoveCollectionItemHandler>();
        services.TryAddScoped<ReorderCollectionItemsHandler>();
        services.TryAddScoped<AutomaticCollectionService>();
        services.TryAddScoped<SetLibraryCollectionSettingsHandler>();
        services.AddScoped<IEventSubscriber<LibraryScanProgressed>, AutomaticCollectionSubscriber>();
        services.TryAddScoped<RedeemInviteHandler>();
        services.TryAddSingleton<IPlaybackSessions, UnavailablePlaybackSessions>();
        return services;
    }
}
