using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Workflows.Events;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Workflows.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// What follows an attempt to build a sold site: the subscription it belongs to gains the entitlement naming it, and the
/// outcome is raised to workflows.
/// </summary>
/// <remarks>
/// Kept apart from <see cref="TenantProvisioningService"/>, which builds the site, so the subscriptions and the workflow
/// events are one collaborator of it rather than three.
/// </remarks>
public sealed class TenantProvisioningFollowUp
{
    private readonly ISubscriptionManager _subscriptionManager;
    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly IShellHost _shellHost;
    private readonly IShellSettingsManager _shellSettingsManager;
    private readonly IClock _clock;
    private readonly IEnumerable<ISubscriptionLifecycleHandler> _lifecycleHandlers;
    private readonly IEnumerable<IWorkflowManager> _workflowManagers;
    private readonly TenantProvisioningPaymentRelease _release;
    private readonly ISiteService _siteService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantProvisioningFollowUp"/> class.
    /// </summary>
    /// <param name="subscriptionManager">The subscriptions, which gain the entitlement to the site once it exists.</param>
    /// <param name="jobStore">The durable provisioning job store.</param>
    /// <param name="shellHost">The shell host, which holds the created tenant's id.</param>
    /// <param name="shellSettingsManager">The manager that tells how a tenant is stored.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="lifecycleHandlers">The handlers told when a subscription stopped being current while its site was built.</param>
    /// <param name="workflowManagers">The workflow manager, when Workflows is enabled; a site without it still provisions.</param>
    /// <param name="release">The service that gives up a site, and leaves staff the refund.</param>
    /// <param name="siteService">The site settings, whose base URL names a host the store answers on.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="children">The child tenants a parent tenant sells.</param>
    public TenantProvisioningFollowUp(
        ISubscriptionManager subscriptionManager,
        ITenantProvisioningJobStore jobStore,
        IShellHost shellHost,
        IShellSettingsManager shellSettingsManager,
        IClock clock,
        IEnumerable<ISubscriptionLifecycleHandler> lifecycleHandlers,
        IEnumerable<IWorkflowManager> workflowManagers,
        TenantProvisioningPaymentRelease release,
        ISiteService siteService,
        ILogger<TenantProvisioningFollowUp> logger,
        SoldChildTenants children = null)
    {
        _subscriptionManager = subscriptionManager;
        _jobStore = jobStore;
        _shellHost = shellHost;
        _shellSettingsManager = shellSettingsManager;
        _clock = clock;
        _lifecycleHandlers = lifecycleHandlers;
        _workflowManagers = workflowManagers;
        _release = release;
        _siteService = siteService;
        _logger = logger;
        Children = children;
    }

    /// <summary>
    /// Gets the child tenants a parent tenant sells, or <see langword="null"/> in the Default tenant's own tests.
    /// </summary>
    internal SoldChildTenants Children { get; }

    /// <summary>
    /// Returns the child tenant of a job, or <see langword="null"/> when there is none or this is not a parent tenant.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal async Task<ChildTenantInfo> FindChildAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
        => Children is { IsAvailable: true } children ? await children.FindAsync(job, cancellationToken) : null;

    /// <summary>
    /// Returns the subscription the site belongs to, or every subscription of the checkout it was bought with when the job
    /// names none.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<IReadOnlyList<Subscription>> FindSubscriptionsAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(job.SubscriptionId) &&
            await _subscriptionManager.FindByIdAsync(job.SubscriptionId, cancellationToken) is { } subscription)
        {
            return [subscription];
        }

        return string.IsNullOrEmpty(job.CheckoutSessionId)
            ? []
            : await _subscriptionManager.GetByCheckoutSessionAsync(job.CheckoutSessionId, cancellationToken);
    }

    /// <summary>
    /// Gives up a job whose site was never recorded, now that the subscription it was bought with has ended.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <param name="siteExists">Whether a site of its name is there all the same, which a person has to judge.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when the refund could not be recorded, so the job stays as it was.</returns>
    internal Task<bool> GiveUpEndedAsync(TenantProvisioningJob job, bool siteExists, CancellationToken cancellationToken)
        => _release.GiveUpEndedAsync(job, siteExists, cancellationToken);

    /// <summary>
    /// Whether staff can have made the site of a refused job by hand, as they are asked to. Such a site has no mark of the job.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal async Task<bool> IsMadeByHandAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
        => job.WaitingForPersonSinceUtc is not null && await _release.HasSiteAsync(job, cancellationToken);

    /// <summary>
    /// Adds the entitlement naming the site and the job that created it to the site's subscription, now that the site
    /// exists.
    /// </summary>
    /// <param name="job">The provisioning job whose site was created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The state the subscription's handlers were asked to bring the site to, or <see langword="null"/> when nobody had to be
    /// asked. An error of theirs is only logged, so the caller checks what became of the site.
    /// </returns>
    /// <remarks>
    /// The site exists for as long as the subscription does. The entitlement lets the site be suspended when the customer
    /// stops paying, and keeps it from ever reaching a tenant this job did not create.
    /// </remarks>
    public async Task<TenantState?> GrantEntitlementAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        var subscriptions = await FindSubscriptionsAsync(job, cancellationToken);
        var subscription = subscriptions.Count > 0 ? subscriptions[0] : null;

        if (subscription is null)
        {
            return null;
        }

        if (job.SubscriptionId is null)
        {
            job.SubscriptionId = subscription.ItemId;
            await _jobStore.UpdateAsync(job, cancellationToken);
        }

        // The tenant's own id, so the entitlement can never reach a later site sold under the same name.
        var child = await FindChildAsync(job, cancellationToken);
        var created = child is null && _shellHost.TryGetSettings(job.TenantName, out var settings) ? settings : null;
        var tenantId = child?.Entry.TenantId ?? created?.TenantId;
        var entitlement = subscription.Entitlements.FirstOrDefault(candidate => NamesSite(candidate, job));

        if (entitlement is null)
        {
            var data = new Dictionary<string, string>
            {
                [SubscriptionConstants.EntitlementData.ProvisioningJobId] = job.ItemId,
            };

            if (!string.IsNullOrEmpty(tenantId))
            {
                data[SubscriptionConstants.EntitlementData.TenantId] = tenantId;
            }

            subscription.Entitlements.Add(new SubscriptionEntitlement
            {
                Kind = SubscriptionConstants.EntitlementKinds.Tenant,
                Value = job.TenantName,
                Data = data,
            });
        }
        else if (!string.IsNullOrEmpty(tenantId) &&
            HasData(entitlement, SubscriptionConstants.EntitlementData.ProvisioningJobId, job.ItemId) &&
            !HasData(entitlement, SubscriptionConstants.EntitlementData.TenantId, tenantId))
        {
            // This job's site was recorded on the subscription but not on the job, and removed before the job was tried again.
            entitlement.Data[SubscriptionConstants.EntitlementData.TenantId] = tenantId;
        }

        // Saved also when it has the entitlement already. A change of the subscription at the same moment, such as its expiry,
        // left the site alone, because its job wasn't recorded yet: the two saves conflict, and the later one starts again.
        await _subscriptionManager.UpdateAsync(subscription, cancellationToken: cancellationToken);

        // The subscription stopped being current while the site was being built (it lapsed, was paused or was canceled
        // outright), and the transition that did it found no site to suspend; nothing else would follow to suspend it. The
        // same goes for an entitlement recorded while its job was not: it acts only once the job says the site was created.
        // One still waiting for its first payment is being started by that payment, which released this job. A site suspended
        // while it was being recorded is switched on again when the subscription is current by now.
        if (IsToBeSuspended(subscription) ||
            (created is not null && IsSuspendedByBilling(created, job)) ||
            SoldChildTenants.IsSuspendedByBilling(child))
        {
            // Saved first: the site's entitlement acts only on a tenant its job records as created.
            await _jobStore.UpdateAsync(job, cancellationToken);
            await _lifecycleHandlers.InvokeAsync(
                (handler, context) => handler.ChangedAsync(context),
                new SubscriptionLifecycleContext(subscription, subscription.Status),
                _logger);

            return subscription.IsCurrent(_clock.UtcNow) ? TenantState.Running : TenantState.Disabled;
        }

        return null;
    }

    /// <summary>
    /// Whether a site runs once it is recorded: it has no subscription, or one that is current or waits for its first
    /// payment. Any other is only recorded to be suspended.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal async Task<bool> IsSiteToRunAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
        => await FindSubscriptionsAsync(job, cancellationToken) is not { Count: > 0 } subscriptions || !IsToBeSuspended(subscriptions[0]);

    /// <summary>
    /// Tells when the workflow event of a finished job is raised. A site is announced once it is on: billing suspends it while
    /// its subscription isn't current, and can fail to switch it on again. It never is once its subscription has ended, or
    /// when it is gone, or its name another's.
    /// </summary>
    /// <param name="job">The finished job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal async Task<SiteAnnouncement> GetAnnouncementAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        if (job.Status != TenantProvisioningStatus.Succeeded)
        {
            return SiteAnnouncement.Now;
        }

        if (await FindChildAsync(job, cancellationToken) is { } child)
        {
            return TenantProvisioningPaymentRelease.HaveEnded(await FindSubscriptionsAsync(job, cancellationToken), _clock.UtcNow)
                ? SiteAnnouncement.Never
                : child.CanEnter && await IsSiteToRunAsync(job, cancellationToken) ? SiteAnnouncement.Now : SiteAnnouncement.Later;
        }

        if (!_shellHost.TryGetSettings(job.TenantName, out var tenant) ||
            !string.Equals(tenant[SubscriptionConstants.ProvisioningJobSetting], job.ItemId, StringComparison.Ordinal) ||
            TenantProvisioningPaymentRelease.HaveEnded(await FindSubscriptionsAsync(job, cancellationToken), _clock.UtcNow))
        {
            return SiteAnnouncement.Never;
        }

        return !tenant.IsDisabled() && await IsSiteToRunAsync(job, cancellationToken) ? SiteAnnouncement.Now : SiteAnnouncement.Later;
    }

    private bool IsToBeSuspended(Subscription subscription)
        => !subscription.IsCurrent(_clock.UtcNow) && subscription.Status != SubscriptionStatus.Incomplete;

    /// <summary>
    /// Whether the job's site is stored in a state its subscription asked for. The tenant held in memory doesn't tell: when
    /// saving it failed it keeps the state that was asked for. It is loaded again then, so that the next try asks once more.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <param name="state">The state that was asked for.</param>
    /// <param name="byBilling">
    /// Whether a disabled site must also be known as disabled by billing, which switches no other site on again.
    /// </param>
    internal async Task<bool> IsSiteStoredAsync(TenantProvisioningJob job, TenantState state, bool byBilling)
    {
        if (await FindChildAsync(job, CancellationToken.None) is { } child)
        {
            return child.State == (state == TenantState.Running ? ChildTenantRuntimeState.Running : ChildTenantRuntimeState.Suspended);
        }

        var stored = await _shellSettingsManager.LoadSettingsAsync(job.TenantName);

        if (stored is null)
        {
            return true;
        }

        if (stored.State == state)
        {
            return state != TenantState.Disabled || !byBilling || IsSuspendedByBilling(stored, job);
        }

        if (_shellHost.TryGetSettings(job.TenantName, out var held) && held.State != stored.State)
        {
            await _shellHost.ReloadShellContextAsync(stored, eventSource: false);
        }

        return false;
    }

    /// <summary>
    /// Whether a site that is set up exists for a job that isn't recorded as created, so nobody has to create it by hand.
    /// </summary>
    /// <param name="job">The provisioning job, not recorded as created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> HasUnrecordedSiteAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        return await InspectSiteAsync(job, cancellationToken) != SoldSiteState.NotSetUp;
    }

    /// <summary>
    /// Tells what an earlier attempt of a job that isn't recorded as created left under the site's name: the process can stop,
    /// or the job fail to save, once Orchard Core finished the site.
    /// </summary>
    /// <param name="job">The provisioning job, not recorded as created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal async Task<SoldSiteState> InspectSiteAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        if (Children is { IsAvailable: true })
        {
            return SoldChildTenants.Inspect(await FindChildAsync(job, cancellationToken));
        }

        // A tenant that is still initializing belongs to a setup that is running.
        if (string.IsNullOrEmpty(job.TenantName) ||
            !_shellHost.TryGetSettings(job.TenantName, out var tenant) ||
            !(tenant.IsRunning() || tenant.IsDisabled()) ||
            !string.Equals(tenant[SubscriptionConstants.ProvisioningJobSetting], job.ItemId, StringComparison.Ordinal))
        {
            return SoldSiteState.NotSetUp;
        }

        // The tenant names the job whose own setup finished it. A site sold before it did can be told by its subscription.
        if (!string.Equals(tenant[SubscriptionConstants.SetUpByJobSetting], job.ItemId, StringComparison.Ordinal) &&
            !await HasEntitlementAsync(job, tenant.TenantId, cancellationToken))
        {
            return SoldSiteState.Unproven;
        }

        return tenant.IsRunning() || IsSuspendedByBilling(tenant, job) ? SoldSiteState.CreatedByJob : SoldSiteState.Disabled;
    }

    /// <summary>
    /// Tells what shows that a job's own setup finished its site, for the log.
    /// </summary>
    /// <param name="job">The provisioning job, whose site was found created by it.</param>
    internal string DescribeProof(TenantProvisioningJob job)
        => Children is { IsAvailable: true }
            ? "the child tenant was created with the checkout of the job"
            : _shellHost.TryGetSettings(job.TenantName, out var tenant) &&
            string.Equals(tenant[SubscriptionConstants.SetUpByJobSetting], job.ItemId, StringComparison.Ordinal)
                ? "the tenant names the job whose setup finished it"
                : "its subscription names the job and the tenant's id";

    // Whether billing disabled the site and nobody changed it since: Orchard Core gives a tenant a new version on every change.
    private static bool IsSuspendedByBilling(ShellSettings tenant, TenantProvisioningJob job)
    {
        var suspendedVersionId = tenant[SubscriptionConstants.SuspendedBySubscriptionSetting];

        // A site disabled while the version was still kept on its job is only marked "true".
        if (string.Equals(suspendedVersionId, "true", StringComparison.OrdinalIgnoreCase))
        {
            suspendedVersionId = job.SuspendedTenantVersionId;
        }

        return tenant.IsDisabled() &&
            !string.IsNullOrEmpty(suspendedVersionId) &&
            string.Equals(suspendedVersionId, tenant.VersionId, StringComparison.Ordinal);
    }

    // Whether the site's subscription names the tenant as created by this job, which is only added once the job's own setup
    // finished the site.
    private async Task<bool> HasEntitlementAsync(TenantProvisioningJob job, string tenantId, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(tenantId) &&
            (await FindSubscriptionsAsync(job, cancellationToken)).Any(subscription => subscription.Entitlements.Any(entitlement =>
                NamesSite(entitlement, job) &&
                HasData(entitlement, SubscriptionConstants.EntitlementData.ProvisioningJobId, job.ItemId) &&
                HasData(entitlement, SubscriptionConstants.EntitlementData.TenantId, tenantId)));

    // Whether an entitlement of a job's site names another tenant than the one that has the name now.
    internal static bool NamesReplacedSite(SubscriptionEntitlement entitlement, TenantProvisioningJob job, ShellSettings tenant)
        => NamesSite(entitlement, job) &&
            HasData(entitlement, SubscriptionConstants.EntitlementData.ProvisioningJobId, job.ItemId) &&
            entitlement.Data.TryGetValue(SubscriptionConstants.EntitlementData.TenantId, out var tenantId) &&
            !string.IsNullOrEmpty(tenantId) &&
            !string.Equals(tenantId, tenant.TenantId, StringComparison.Ordinal);

    private static bool NamesSite(SubscriptionEntitlement entitlement, TenantProvisioningJob job)
        => entitlement.Kind == SubscriptionConstants.EntitlementKinds.Tenant &&
            string.Equals(entitlement.Value, job.TenantName, StringComparison.OrdinalIgnoreCase);

    private static bool HasData(SubscriptionEntitlement entitlement, string key, string value)
        => entitlement.Data is not null &&
            entitlement.Data.TryGetValue(key, out var stored) &&
            string.Equals(stored, value, StringComparison.Ordinal);

    /// <summary>
    /// Adds the entitlement naming a site an operator created by hand, once its job is marked as created, so that site is
    /// suspended with its subscription like any other. Call it before saving the job.
    /// </summary>
    /// <param name="job">The provisioning job, marked as created.</param>
    /// <param name="requestHost">
    /// The host this site answers on now, without a port: a tenant with no host of its own is only recognized there, since
    /// the same path on another host is another site. <see langword="null"/> when there is no request.
    /// </param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What came of it.</returns>
    /// <remarks>
    /// The job was often abandoned because its name was taken, so the tenant answering to that name can be somebody
    /// else's: it is never taken for this job's by its name alone. The site is the tenant at the address the operator gave,
    /// or, without one, the tenant this job itself saved. A tenant that belongs to another job is never used. When the
    /// operator gave the site another name, the job takes that name, which is the one the entitlement acts on.
    /// </remarks>
    public async Task<HandMadeSiteLink> GrantHandMadeEntitlementAsync(TenantProvisioningJob job, string requestHost, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (await FindChildAsync(job, cancellationToken) is { } child)
        {
            return await GrantChildEntitlementAsync(job, child, cancellationToken);
        }

        var found = FindHandMadeTenant(job, job.SiteUrl, await GetHostsOfStoreAsync(requestHost));

        // Without an address it is the site the job saved itself. The customer opens it at the address it has now.
        if (found is not null && string.IsNullOrWhiteSpace(job.SiteUrl))
        {
            job.SiteUrl = TenantProvisioningRecorder.BuildSiteUrl(job, found);
        }

        var tenant = found is not null && !await IsOfAnotherJobAsync(found, job, cancellationToken) ? found : null;

        job.IsSiteUnlinked = tenant is null && !await StandsForTenantOfItsNameAsync(job, found, cancellationToken);
        job.TenantName = tenant?.Name ?? job.TenantName;

        if ((await FindSubscriptionsAsync(job, cancellationToken)).Count == 0)
        {
            return tenant?.IsDisabled() == true ? HandMadeSiteLink.SiteDisabled : HandMadeSiteLink.NoSubscription;
        }

        if (tenant is null)
        {
            return HandMadeSiteLink.SiteNotFound;
        }

        var asked = await GrantEntitlementAsync(job, cancellationToken);

        if (asked is null || await IsSiteStoredAsync(job, asked.Value, byBilling: true))
        {
            return tenant.IsDisabled() && asked is null ? HandMadeSiteLink.SiteDisabled : HandMadeSiteLink.Linked;
        }

        return await IsSiteStoredAsync(job, TenantState.Disabled, byBilling: false) && asked == TenantState.Disabled
            ? HandMadeSiteLink.SiteDisabled
            : HandMadeSiteLink.StateNotChanged;
    }

    // Closes a job whose child tenant exists: staff invited its administrator, or finished what an attempt could not.
    private async Task<HandMadeSiteLink> GrantChildEntitlementAsync(TenantProvisioningJob job, ChildTenantInfo child, CancellationToken cancellationToken)
    {
        job.RequestedName = job.SiteName;
        job.TenantName = child.Entry.TenantName;
        job.SiteUrl = child.Address;
        job.IsSiteUnlinked = false;

        var isSuspended = child.State == ChildTenantRuntimeState.Suspended;

        if ((await FindSubscriptionsAsync(job, cancellationToken)).Count == 0)
        {
            return isSuspended ? HandMadeSiteLink.SiteDisabled : HandMadeSiteLink.NoSubscription;
        }

        var asked = await GrantEntitlementAsync(job, cancellationToken);

        return asked is null || await IsSiteStoredAsync(job, asked.Value, byBilling: true)
            ? isSuspended && asked is null ? HandMadeSiteLink.SiteDisabled : HandMadeSiteLink.Linked
            : HandMadeSiteLink.StateNotChanged;
    }

    /// <summary>
    /// Whether the site at an address is one the job didn't save itself, such as one made by hand. Connecting it to the purchase
    /// takes the right to manage tenants.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <param name="siteUrl">The address staff gave, or <see langword="null"/> for the one the job has.</param>
    /// <param name="requestHost">The host this site answers on now, or <see langword="null"/> when there is no request.</param>
    public async Task<bool> IsSiteOfAnotherOriginAsync(TenantProvisioningJob job, string siteUrl, string requestHost)
    {
        ArgumentNullException.ThrowIfNull(job);

        return FindHandMadeTenant(job, string.IsNullOrWhiteSpace(siteUrl) ? job.SiteUrl : siteUrl, await GetHostsOfStoreAsync(requestHost)) is { } tenant && !IsSavedBy(tenant, job);
    }

    /// <summary>
    /// Whether staff have to give the address of the customer's site, or another one, to close a job. The address of a site that is
    /// known to be another purchase's is never taken. When a tenant that the job didn't save has its name, that tenant can be this
    /// customer's site or not, so an address is needed, and one that leads to no site here has to be one of a site somewhere else.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <param name="siteUrl">The address staff gave, or <see langword="null"/> for the one the job has.</param>
    /// <param name="requestHost">The host this site answers on now, or <see langword="null"/> when there is no request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> NeedsSiteAddressAsync(TenantProvisioningJob job, string siteUrl, string requestHost, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        var hosts = await GetHostsOfStoreAsync(requestHost);
        var address = (string.IsNullOrWhiteSpace(siteUrl) ? job.SiteUrl : siteUrl)?.Trim();

        if (!string.IsNullOrEmpty(address) && FindHandMadeTenant(job, address, hosts) is { } found)
        {
            return !IsSavedBy(found, job) && await IsKnownAsAnothersAsync(found, cancellationToken);
        }

        if (!_shellHost.TryGetSettings(job.TenantName, out var named) || IsSavedBy(named, job))
        {
            return false;
        }

        return string.IsNullOrEmpty(address) ||
            address[0] == '/' ||
            !Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            hosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);
    }

    // The hosts this store answers on: the one of this request, the one of the site's base URL, and those the default tenant names.
    private async Task<string[]> GetHostsOfStoreAsync(string requestHost)
        =>
        [
            requestHost,
            Uri.TryCreate((await _siteService.GetSiteSettingsAsync()).BaseUrl, UriKind.Absolute, out var baseUrl) ? baseUrl.Host : null,
            .. _shellHost.GetAllSettings().Where(settings => settings.IsDefaultShell()).SelectMany(settings => settings.RequestUrlHosts).Select(HostName),
        ];

    // Whether a job that wasn't linked stands for the tenant that has its name: the site it saved itself, not what a failed setup
    // left, or the one staff gave the address of. Any other tenant of the name can be anybody's.
    private async Task<bool> StandsForTenantOfItsNameAsync(TenantProvisioningJob job, ShellSettings found, CancellationToken cancellationToken)
    {
        if (!_shellHost.TryGetSettings(job.TenantName, out var named) || named.IsUninitialized())
        {
            return false;
        }

        return IsSavedBy(named, job) ||
            (string.Equals(named.Name, found?.Name, StringComparison.OrdinalIgnoreCase) && !await IsKnownAsAnothersAsync(named, cancellationToken));
    }

    // Whether a tenant is known to be the site of another purchase: it names another job, or that purchase's subscription names it.
    private async Task<bool> IsKnownAsAnothersAsync(ShellSettings tenant, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(tenant[SubscriptionConstants.ProvisioningJobSetting]) ||
            (await _jobStore.GetByTenantNameAsync(tenant.Name, cancellationToken) is { } newest && await HasEntitlementAsync(newest, tenant.TenantId, cancellationToken));

    private static bool IsSavedBy(ShellSettings tenant, TenantProvisioningJob job)
        => string.Equals(tenant[SubscriptionConstants.ProvisioningJobSetting], job.ItemId, StringComparison.Ordinal);

    // Whether a tenant belongs to another job than the one being closed. The tenant names the job that saved it, and one created
    // by hand names none. Billing acts for the newest job that created a site of the tenant's name.
    private async Task<bool> IsOfAnotherJobAsync(ShellSettings tenant, TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        var savedBy = tenant[SubscriptionConstants.ProvisioningJobSetting];
        var isOwn = string.Equals(savedBy, job.ItemId, StringComparison.Ordinal);

        if (!isOwn && !string.IsNullOrEmpty(savedBy))
        {
            return true;
        }

        var newest = await _jobStore.GetByTenantNameAsync(tenant.Name, cancellationToken);

        if (newest is null || string.Equals(newest.ItemId, job.ItemId, StringComparison.Ordinal))
        {
            return false;
        }

        // An older job sold the name before, and its site was removed since: the tenant names the job being closed, or the older job's
        // subscription names a tenant that is gone.
        return newest.CreatedUtc >= job.CreatedUtc ||
            (!isOwn && !(await FindSubscriptionsAsync(newest, cancellationToken)).Any(subscription => subscription.Entitlements.Any(entitlement => NamesReplacedSite(entitlement, newest, tenant))));
    }

    /// <summary>
    /// Links a job staff marked as created with <see cref="GrantHandMadeEntitlementAsync"/> and saves it. An error is logged
    /// and cancels the session, so nobody is told of a job that wasn't saved.
    /// </summary>
    /// <param name="job">The provisioning job, marked as created.</param>
    /// <param name="requestHost">The host this site answers on now, or <see langword="null"/> when there is no request.</param>
    /// <param name="session">The session that tracks the job. It is committed here.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What came of it, or <see cref="HandMadeSiteLink.NotSaved"/> when the job is as it was.</returns>
    public async Task<HandMadeSiteLink> SaveHandMadeSiteAsync(TenantProvisioningJob job, string requestHost, ISession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(session);

        try
        {
            var link = await GrantHandMadeEntitlementAsync(job, requestHost, cancellationToken);

            await _jobStore.UpdateAsync(job, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);

            // A database error while billing was told of the site is only logged. It cancels the session, which then saves
            // nothing and doesn't say so.
            if ((await _jobStore.FindByIdAsync(job.ItemId, cancellationToken))?.Status == TenantProvisioningStatus.Succeeded)
            {
                return link;
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The provisioning job '{JobId}' could not be saved as created.", job.ItemId);
        }

        // Nothing of the job is saved later with the request.
        await session.CancelAsync();

        return HandMadeSiteLink.NotSaved;
    }

    // The set-up tenant at an address, or the one the job saved itself when there is none.
    private ShellSettings FindHandMadeTenant(TenantProvisioningJob job, string siteUrl, string[] hostsOfStore)
    {
        var tenants = _shellHost.GetAllSettings()
            .Where(settings => !settings.IsDefaultShell() && !settings.IsUninitialized() && (Children is not { IsAvailable: true } || settings.IsChildTenant()))
            .ToArray();

        if (string.IsNullOrWhiteSpace(siteUrl))
        {
            return tenants.FirstOrDefault(settings => string.Equals(settings[SubscriptionConstants.ProvisioningJobSetting], job.ItemId, StringComparison.Ordinal));
        }

        var address = siteUrl.Trim();
        string host = null;

        if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            host = uri.Host;
            address = uri.AbsolutePath;
        }
        else if (!address.StartsWith('/'))
        {
            return null;
        }

        var prefix = address.Trim('/').Split('/', '?', '#')[0];

        // A tenant with a host of its own answers there only; one without answers on this site's hosts, under its prefix.
        var matches = tenants
            .Where(settings => settings.RequestUrlHosts.Length == 0
                ? !string.IsNullOrEmpty(settings.RequestUrlPrefix) && (host is null || hostsOfStore.Contains(host, StringComparer.OrdinalIgnoreCase))
                : host is not null && settings.RequestUrlHosts.Any(candidate => string.Equals(HostName(candidate), host, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        return Pick(matches.Where(settings => settings.RequestUrlHosts.Length > 0), prefix) ?? Pick(matches.Where(settings => settings.RequestUrlHosts.Length == 0), prefix);
    }

    private static ShellSettings Pick(IEnumerable<ShellSettings> tenants, string prefix)
        => tenants.FirstOrDefault(settings => string.Equals(settings.RequestUrlPrefix ?? string.Empty, prefix, StringComparison.OrdinalIgnoreCase)) ??
            tenants.FirstOrDefault(settings => string.IsNullOrEmpty(settings.RequestUrlPrefix));

    private static string HostName(string host)
        => Uri.TryCreate("http://" + host, UriKind.Absolute, out var uri) ? uri.Host : host;

    /// <summary>
    /// Raises the workflow event for the attempt's outcome: the site was created, it was abandoned, or it was refused and
    /// waits for a person. A failure that will be retried raises nothing.
    /// </summary>
    /// <param name="job">The provisioning job, after the attempt.</param>
    /// <param name="failure">Why the attempt failed, or <see langword="null"/> when the site was created.</param>
    public async Task RaiseAsync(TenantProvisioningJob job, string failure)
    {
        // The workflow manager is optional; a site without Workflows still provisions.
        var workflowManager = _workflowManagers.FirstOrDefault();

        if (workflowManager is null)
        {
            return;
        }

        var input = new Dictionary<string, object>
        {
            ["TenantName"] = job.TenantName,
            ["JobId"] = job.ItemId,
            ["OwnerId"] = job.OwnerId,
            ["ContactEmail"] = job.ContactEmail,
            ["SiteUrl"] = job.SiteUrl,
            ["AttemptCount"] = job.AttemptCount,

            // Tells a job that is still open, and creates the site once somebody changed the reason, from an abandoned one.
            ["IsWaitingForPerson"] = job.IsWaitingForPerson,
        };

        if (failure is not null)
        {
            input["Errors"] = new Dictionary<string, string> { ["Provisioning"] = failure };
        }

        // A terminal failure and a retryable one are different messages: the first needs somebody to act,
        // the second is noise if it is announced every time.
        var eventName = failure is null
            ? SubscribedTenantSetupSucceededEvent.EventName
            : job.Status == TenantProvisioningStatus.Abandoned || job.IsWaitingForPerson ? SubscribedTenantFailedSetupEvent.EventName : null;

        if (eventName is null)
        {
            return;
        }

        try
        {
            await workflowManager.TriggerEventAsync(eventName, input, correlationId: "TenantAutoSetup_" + job.TenantName);
        }
        catch (Exception exception)
        {
            // A workflow failure must not undo a site that was created.
            _logger.LogError(exception, "Failed to raise the '{EventName}' workflow event for tenant '{TenantName}'.", eventName, job.TenantName);
        }
    }
}
