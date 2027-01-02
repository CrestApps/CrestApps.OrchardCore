using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Models;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// Creates and changes the child tenants of the current parent tenant for another module, such as one that sells sites.
/// Every operation makes sure of a state instead of making a change, so it can be repeated after a crash or a retry. The
/// parent policy, the limits and the activity log apply as they do to a person.
/// </summary>
/// <remarks>
/// It is registered in parent tenants only. A module that also runs elsewhere asks for
/// <c>IEnumerable&lt;IChildTenantProvisioner&gt;</c> and uses the first one, if any.
/// </remarks>
public interface IChildTenantProvisioner
{
    /// <summary>
    /// Returns the names of the setup recipes the parent policy allows for a new child tenant.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<string>> GetRecipeNamesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a request against the parent policy and the addresses in use. Nothing is reserved: the same request can be
    /// refused later.
    /// </summary>
    /// <param name="request">The creation request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ChildTenantRequestCheck> CheckAsync(CreateChildTenantRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes sure the child tenant of a request exists and is set up. A repeat finds the child tenant by its
    /// <see cref="CreateChildTenantRequest.CreationKey"/>, or by its address together with its owner. One whose setup failed is
    /// created again, and one whose setup was interrupted is finished.
    /// </summary>
    /// <param name="request">The creation request, with a creation key, an owner or both.</param>
    /// <param name="actor">Who the activity log records the change for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. A change that began is finished.</param>
    Task<EnsureChildTenantResult> EnsureCreatedAsync(CreateChildTenantRequest request, HierarchyActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes sure child tenants are suspended. One that is suspended already keeps who suspended it and why.
    /// </summary>
    /// <param name="target">The child tenants.</param>
    /// <param name="actor">Who the activity log records the change for.</param>
    /// <param name="reason">Why they are suspended, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. A change that began is finished.</param>
    Task<ChildTenantChanges> EnsureSuspendedAsync(ChildTenantTarget target, HierarchyActor actor, string reason = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes sure child tenants are running. A child tenant that a person suspended, or keeps suspended, stays suspended
    /// unless the caller asks for it.
    /// </summary>
    /// <param name="target">The child tenants.</param>
    /// <param name="actor">Who the activity log records the change for.</param>
    /// <param name="includeSuspendedByPerson">Whether a suspension a person made is lifted too.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. A change that began is finished.</param>
    Task<ChildTenantChanges> EnsureResumedAsync(ChildTenantTarget target, HierarchyActor actor, bool includeSuspendedByPerson = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes sure child tenants are removed, or that their removal is scheduled when the parent policy keeps removed child
    /// tenants for some days. One that runs is suspended first. One that does not exist any more is in the wanted state.
    /// </summary>
    /// <param name="target">The child tenants.</param>
    /// <param name="actor">Who the activity log records the change for.</param>
    /// <param name="reason">Why they are removed, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. A change that began is finished.</param>
    Task<ChildTenantChanges> EnsureRemovedAsync(ChildTenantTarget target, HierarchyActor actor, string reason = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the feature profiles a <see cref="ChildTenantPlan"/> may use here.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<TenantFeatureProfile>> GetFeatureProfilesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns what a child tenant uses of what its plan counts.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="amounts">Amounts of a kind, such as the limits of another plan, to write as people read them.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What is used, empty when the child tenant doesn't run or counts nothing.</returns>
    Task<IReadOnlyList<ChildTenantUsage>> GetUsageAsync(string entryId, IReadOnlyCollection<KeyValuePair<string, long>> amounts = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes sure child tenants are on a plan. Set <see cref="ChildTenantPlan.ManagedBy"/> so that only the caller changes it
    /// from then on. Features the plan doesn't include stay on, and <see cref="ChildTenantChange.FeaturesOutsidePlan"/> lists
    /// them. The higher limits a person granted stay, unless the plan names its own.
    /// </summary>
    /// <param name="target">The child tenants.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="actor">Who the activity log records the change for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. A change that began is finished.</param>
    Task<ChildTenantChanges> EnsurePlanAsync(ChildTenantTarget target, ChildTenantPlan plan, HierarchyActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes sure the first local administrator of a child tenant is invited by e-mail. Someone who was sent an invitation at the
    /// same address, or who accepted one, is not invited again.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="administrator">The person.</param>
    /// <param name="actor">Who the activity log records the change for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TenantHierarchyResult> EnsureAdministratorInvitedAsync(string entryId, ChildAdministratorRequest administrator, HierarchyActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the child tenant a creation key made, with its live state, or <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="creationKey">The <see cref="CreateChildTenantRequest.CreationKey"/> it was created with.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ChildTenantInfo> FindByCreationKeyAsync(string creationKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the child tenant with a tenant name, with its live state, or <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="tenantName">The tenant name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ChildTenantInfo> FindByTenantNameAsync(string tenantName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the child tenants that belong to a record, with their live state.
    /// </summary>
    /// <param name="owner">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ChildTenantInfo>> FindByOwnerAsync(RecordRef owner, CancellationToken cancellationToken = default);
}
