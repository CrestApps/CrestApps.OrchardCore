using CrestApps.OrchardCore.TenantHierarchy.Models;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// The only code path that reaches another tenant of a hierarchy. The caller is always the tenant whose code is
/// running, identified by its own shell settings and never by request input. The other side is resolved from
/// host-controlled settings only, and the parent-child link must hold in both directions. No authorization or other
/// code that depends on the current HTTP request runs inside the other tenant's scope.
/// </summary>
public interface ITenantHierarchyBroker
{
    /// <summary>
    /// Lists the child tenants of the current parent tenant, joined with their live state.
    /// </summary>
    Task<IReadOnlyList<ChildTenantInfo>> ListChildrenAsync();

    /// <summary>
    /// Returns a child tenant of the current parent tenant, or <see langword="null"/> when the entry does not exist.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    Task<ChildTenantInfo> GetChildAsync(string entryId);

    /// <summary>
    /// Returns a child tenant of the current parent tenant with the state that is stored now, past the copy this server
    /// loaded earlier. Call it while the lock on the child tenant is held, before the state decides about a change.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <returns>The child tenant, or <see langword="null"/> when the entry does not exist.</returns>
    Task<ChildTenantInfo> RefreshChildAsync(string entryId);

    /// <summary>
    /// Links a registry entry to the tenant that was written for it, when the creation was interrupted before the entry
    /// was told which tenant is its own. The tenant must name both this parent and the entry. For an entry that names its
    /// tenant, it tells whether that tenant still exists and still belongs to this parent.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    Task<ChildTenantLinkResult> LinkChildAsync(string entryId);

    /// <summary>
    /// Takes the secrets out of the setup errors the registry of the current parent tenant stores.
    /// </summary>
    Task RedactErrorsAsync();

    /// <summary>
    /// Returns whether a host is already used by any tenant of the application. It reveals nothing else.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="exceptEntryId">
    /// The registry entry of a child tenant of the current parent tenant whose own tenant may use the host, or
    /// <see langword="null"/>.
    /// </param>
    Task<bool> IsHostInUseAsync(string host, string exceptEntryId = null);

    /// <summary>
    /// Writes the shell settings of a new child tenant of the current parent tenant. The registry entry must already
    /// be saved with <see cref="ChildTenantStatus.Provisioning"/>.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="database">The database settings produced by the provisioner.</param>
    Task<TenantHierarchyResult> CreateChildSettingsAsync(string entryId, ChildDatabaseProvisioningResult database);

    /// <summary>
    /// Runs the setup of a child tenant of the current parent tenant. It needs an HTTP context, so it normally runs
    /// in a background job after the request that created the tenant. A setup that was interrupted after the tenant
    /// started is finished: the setup account is turned off and the child tenant becomes ready. One that is suspended
    /// becomes ready as well, and its setup account is turned off once it runs. A running child tenant whose setup account
    /// was not turned off is finished in the same way, whatever its entry says.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    Task<TenantHierarchyResult> SetupChildAsync(string entryId);

    /// <summary>
    /// Updates the slug, display name and description of a child tenant of the current parent tenant.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    Task<TenantHierarchyResult> UpdateChildSettingsAsync(string entryId);

    /// <summary>
    /// Disables a child tenant of the current parent tenant.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="isMaintenance">Whether its visitors are told that it is down for maintenance and back soon.</param>
    Task<TenantHierarchyResult> SuspendChildAsync(string entryId, bool isMaintenance = false);

    /// <summary>
    /// Enables a suspended child tenant of the current parent tenant, and finishes its setup when that was interrupted. It
    /// stays suspended when the setup account cannot be turned off.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    Task<TenantHierarchyResult> ResumeChildAsync(string entryId);

    /// <summary>
    /// Reloads a child tenant of the current parent tenant.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    Task<TenantHierarchyResult> ReloadChildAsync(string entryId);

    /// <summary>
    /// Removes a suspended or uninitialized child tenant of the current parent tenant, then removes its database
    /// through the provisioner. When the tenant is gone already, because a removal or a creation was interrupted, only
    /// its database is removed. When the tenant belongs to another parent or to none by now, nothing is removed. A
    /// suspended child tenant is not removed while its entry says that its setup did not succeed, or that it is discarded.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    Task<TenantHierarchyResult> RemoveChildAsync(string entryId);

    /// <summary>
    /// Lists the features a child tenant of the current parent tenant can enable, with their state.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    Task<IReadOnlyList<ChildFeatureInfo>> GetChildFeaturesAsync(string entryId);

    /// <summary>
    /// Returns what a child tenant counts for its plan. A child tenant without a plan, or that is not running, counts nothing.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="amounts">Amounts of a kind, such as the limits of another plan, to write as people read them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<IReadOnlyList<ChildTenantUsage>> GetChildUsageAsync(string entryId, IReadOnlyCollection<KeyValuePair<string, long>> amounts = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets where the data of a child tenant is, for the parent's own work on it, such as a backup. Callers check the
    /// permission of that work, and never show what they get.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The data, or <see langword="null"/> when the child tenant is gone or was never set up.</returns>
    Task<ChildTenantData> GetChildDataAsync(string entryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes an empty database and folder beside the ones a child tenant uses, for a copy of it. The child tenant isn't
    /// touched. Remove them with <see cref="RemoveChildPlaceAsync"/> when they aren't used.
    /// </summary>
    /// <param name="entryId">The entry identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The place, or why none could be made.</returns>
    Task<ChildTenantPlaceResult> CreateChildPlaceAsync(string entryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a child tenant to another of its databases and folders, and keeps the ones it used. It answers with its
    /// maintenance page for the seconds this takes. Afterwards it does nothing by itself until
    /// <see cref="ReleaseChildWorkAsync"/>. When the application stops in between, call it again with the same identifier.
    /// </summary>
    /// <param name="entryId">The entry identifier.</param>
    /// <param name="placeId">The identifier of the place.</param>
    /// <param name="restorePointUtc">The UTC moment the data there shows, or <see langword="null"/> for a place it had before.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests, which are heard before the switch begins.</param>
    /// <returns>What came of it.</returns>
    Task<ChildTenantSwitchResult> SwitchChildAsync(string entryId, string placeId, DateTime? restorePointUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a database and folder a child tenant doesn't use.
    /// </summary>
    /// <param name="entryId">The entry identifier.</param>
    /// <param name="placeId">The identifier of the place.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result. Removing one that is gone succeeds.</returns>
    Task<TenantHierarchyResult> RemoveChildPlaceAsync(string entryId, string placeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lets a child tenant that was restored work by itself again, after it caught up with what happened outside it.
    /// </summary>
    /// <param name="entryId">The entry identifier.</param>
    /// <param name="skipCatchUp">Whether it starts although it may not know what happened, which a person decides after catching up failed.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result. When catching up fails, the work stays on hold.</returns>
    Task<TenantHierarchyResult> ReleaseChildWorkAsync(string entryId, bool skipCatchUp = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Enables or disables features in a child tenant of the current parent tenant. Features the child may not
    /// enable and features that are always enabled are ignored.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="featureIds">The feature identifiers.</param>
    /// <param name="enable"><see langword="true"/> to enable the features, <see langword="false"/> to disable them.</param>
    Task<TenantHierarchyResult> SetChildFeaturesAsync(string entryId, IEnumerable<string> featureIds, bool enable);

    /// <summary>
    /// Lists the role names of a child tenant of the current parent tenant, for the access grant editor.
    /// </summary>
    /// <param name="entryId">The registry entry identifier, or <see langword="null"/> for the roles of the setup recipes.</param>
    Task<IReadOnlyList<string>> GetChildRolesAsync(string entryId);

    /// <summary>
    /// Returns the base address of the parent of the current child tenant.
    /// </summary>
    Task<string> GetParentAddressAsync();

    /// <summary>
    /// Redeems a one-time code for the current child tenant. Returns <see langword="null"/> when the code is unknown,
    /// expired, already used, issued for another tenant or does not match the verifier.
    /// </summary>
    /// <param name="code">The one-time code.</param>
    /// <param name="codeVerifier">The PKCE code verifier.</param>
    Task<DelegatedAccessRedemption> RedeemCodeAsync(string code, string codeVerifier);

    /// <summary>
    /// Validates a delegated access session of the current child tenant with its parent.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    Task<DelegatedSessionValidation> ValidateSessionAsync(string sessionId);

    /// <summary>
    /// Ends a delegated access session of the current child tenant.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="reason">Why the session ended.</param>
    Task EndSessionAsync(string sessionId, string reason);

    /// <summary>
    /// Returns the feature profiles the current parent may give a child tenant: those its policy names and
    /// that exist on the platform.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<TenantFeatureProfile>> GetFeatureProfilesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether a plan can be given to a child tenant of the current parent, and why not.
    /// </summary>
    /// <param name="plan">The plan, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TenantHierarchyResult> CheckPlanAsync(ChildTenantPlan plan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the plan of a child tenant in the registry and in its shell settings, which restarts it. A plan that is refused
    /// changes nothing. Features the plan doesn't include stay on until someone turns them off.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="plan">The plan, or <see langword="null"/> to take it away.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TenantHierarchyResult> SetChildPlanAsync(string entryId, ChildTenantPlan plan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Invites the first local administrator of a running child tenant. Their account is made without a password, and a link lets
    /// them set one. A repeat replaces the link, and a different address moves the account to it until the person accepted.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="email">The e-mail address.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ChildAdministratorInvitation> InviteChildAdministratorAsync(string entryId, string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells the parent of the current child tenant that its first administrator set a password.
    /// </summary>
    /// <param name="userId">The identifier of the account.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task ReportAdministratorAcceptedAsync(string userId, CancellationToken cancellationToken = default);
}
