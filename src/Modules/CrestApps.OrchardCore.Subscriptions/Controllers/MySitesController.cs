using CrestApps.OrchardCore.Subscriptions.Core.Services;
using System.Security.Claims;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Controllers;

/// <summary>
/// Shows a customer the sites they have bought and how far along each one is.
/// </summary>
/// <remarks>
/// Creating a site takes long enough that a customer who is shown nothing assumes the purchase failed. This
/// page is what turns a wait into a status, and it is honest about the one outcome that needs a person:
/// a job that has failed enough times to be abandoned says so, rather than spinning forever.
/// </remarks>
[Feature(SubscriptionConstants.Features.Tenants)]
[Admin("my-sites/{action}/{itemId?}", "MySites{action}")]
[CustomerAdminPage]
public sealed class MySitesController : Controller
{
    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MySitesController"/> class.
    /// </summary>
    /// <param name="jobStore">The durable provisioning job store.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="htmlLocalizer">The html localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MySitesController(
        ITenantProvisioningJobStore jobStore,
        IAuthorizationService authorizationService,
        IHtmlLocalizer<MySitesController> htmlLocalizer,
        IStringLocalizer<MySitesController> stringLocalizer)
    {
        _jobStore = jobStore;
        _authorizationService = authorizationService;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the signed-in customer's sites.
    /// </summary>
    /// <param name="pagerParameters">The page to show.</param>
    /// <param name="pagerOptions">The site's pager options.</param>
    /// <param name="shapeFactory">The shape factory the pager is built with.</param>
    [Admin("my-sites", "MySitesIndex")]
    public async Task<IActionResult> Index(
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] SoldSiteStates states,
        [FromServices] IEnumerable<SoldSiteTerms> terms)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageOwnSubscriptions))
        {
            return Forbid();
        }

        var ownerId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(ownerId))
        {
            return Forbid();
        }

        var jobs = (await _jobStore.GetByOwnerAsync(ownerId)).OrderByDescending(job => job.CreatedUtc).ToArray();
        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var page = jobs.Skip(pager.GetStartIndex()).Take(pager.PageSize).ToArray();

        var sites = new List<CustomerSite>(page.Length);

        foreach (var job in page)
        {
            sites.Add(new CustomerSite(job, await states.IsSuspendedAsync(job, HttpContext.RequestAborted)));
        }

        return View(new TenantProvisioningListViewModel
        {
            Jobs = page,
            HasTerms = terms.Any() && jobs.Length > 0,
            List = new AdminListContext<CustomerSite>
            {
                Source = sites,
                Pager = await shapeFactory.PagerAsync(pager, jobs.Length, new RouteData()),
            },
        });
    }
}

/// <summary>
/// The administration view of every site being built, including the ones that need a person.
/// </summary>
/// <remarks>
/// A job that was abandoned, or refused and needs attention, means somebody paid and did not get their site. Neither can
/// be resolved automatically, so they need a screen where an operator can see them, retry once they have fixed whatever
/// caused it, or close them.
/// </remarks>
[Feature(SubscriptionConstants.Features.Tenants)]
[Admin("provisioning/{action}/{itemId?}", "TenantProvisioning{action}")]
public sealed class TenantProvisioningAdminController : Controller
{
    /// <summary>
    /// The status to list the jobs that wait for a person by. It isn't a status of its own: such a job is tried again too.
    /// </summary>
    internal const string NeedsAttention = "NeedsAttention";

    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly ITenantProvisioningService _provisioningService;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantProvisioningAdminController"/> class.
    /// </summary>
    /// <param name="jobStore">The durable provisioning job store.</param>
    /// <param name="provisioningService">The service that builds a site.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier used to surface outcomes.</param>
    /// <param name="htmlLocalizer">The html localizer.</param>
    public TenantProvisioningAdminController(
        ITenantProvisioningJobStore jobStore,
        ITenantProvisioningService provisioningService,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<TenantProvisioningAdminController> htmlLocalizer)
    {
        _jobStore = jobStore;
        _provisioningService = provisioningService;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists every provisioning job.
    /// </summary>
    /// <param name="status">
    /// The name of the <see cref="TenantProvisioningStatus"/> to show, <c>NeedsAttention</c> for the jobs that wait for a
    /// person, or anything else for every job.
    /// </param>
    /// <param name="pagerParameters">The page to show.</param>
    /// <param name="pagerOptions">The site's pager options.</param>
    /// <param name="shapeFactory">The shape factory the pager is built with.</param>
    /// <param name="displayText">The labels for stored statuses.</param>
    /// <param name="siteService">The site service, which holds the onboarding settings.</param>
    /// <param name="children">Says whether this tenant can sell sites, and whether they are its child tenants.</param>
    [Admin("provisioning", "TenantProvisioningIndex")]
    public async Task<IActionResult> Index(
        string status,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] SubscriptionDisplayText displayText,
        [FromServices] ISiteService siteService,
        [FromServices] SoldChildTenants children)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        if (!children.CanSell)
        {
            await _notifier.WarningAsync(H["This site can't sell sites: only the Default tenant and a parent tenant can. Your platform administrator can make it a parent tenant."]);
        }

        // An upgraded store that never sold a site on a prefix of its own address keeps that off, and so may have nowhere
        // for a sold site to answer; the operator is told here, where they watch sales.
        if (children.CanSell && !children.IsAvailable && !(await siteService.GetSettingsAsync<SubscriptionOnboardingSettings>()).GivesSoldSitesAnAddress())
        {
            await _notifier.WarningAsync(H["A sold site has nowhere to answer unless its buyer enters a domain of their own, so other purchases are refused. Set a base domain, or turn on selling sites on a prefix of this site's own address, under Settings, Subscriptions, Tenant onboarding."]);
        }

        var statuses = Enum.GetValues<TenantProvisioningStatus>()
            .Select(value => new SelectListItem(displayText.ProvisioningStatusName(value), value.ToString()))
            .Prepend(new SelectListItem(displayText.NeedsAttention, NeedsAttention))
            .ToList();
        var selected = statuses.Find(option => string.Equals(option.Value, status, StringComparison.OrdinalIgnoreCase));
        selected?.Selected = true;
        statuses.Insert(0, new SelectListItem(H["Any status"].Value, string.Empty, selected is null));

        // A job shows one label, so it is listed by that one only.
        var jobs = (await _jobStore.GetAllAsync())
            .Where(job => selected is null || selected.Value == (job.IsWaitingForPerson ? NeedsAttention : job.Status.ToString()))
            .OrderByDescending(job => job.CreatedUtc)
            .ToArray();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var routeData = new RouteData();

        if (selected is not null)
        {
            routeData.Values.TryAdd(nameof(status), selected.Value);
        }

        var page = jobs.Skip(pager.GetStartIndex()).Take(pager.PageSize).ToArray();

        // The status filter renders at the end of the list's toolbar.
        var filters = await shapeFactory.CreateAsync("TenantProvisioningListFilters", Arguments.From(new
        {
            Statuses = statuses,
        }));

        return View(new TenantProvisioningListViewModel
        {
            Jobs = page,
            List = new AdminListContext<TenantProvisioningJob>
            {
                Source = page,
                ToolbarActions = filters,
                Pager = await shapeFactory.PagerAsync(pager, jobs.Length, routeData),
            },
        });
    }

    /// <summary>
    /// Tries a job again straight away.
    /// </summary>
    /// <param name="itemId">The provisioning job identifier.</param>
    /// <param name="session">The database session, committed here to know that the job was saved.</param>
    /// <param name="logger">The logger.</param>
    [HttpPost]
    public async Task<IActionResult> Retry(string itemId, [FromServices] ISession session, [FromServices] ILogger<TenantProvisioningAdminController> logger)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var job = string.IsNullOrEmpty(itemId) ? null : await _jobStore.FindByIdAsync(itemId);

        if (job is null)
        {
            return NotFound();
        }

        if (job.Status == TenantProvisioningStatus.Succeeded)
        {
            await _notifier.WarningAsync(H["That site has already been created."]);

            return RedirectToAction(nameof(Index));
        }

        if (job.Status == TenantProvisioningStatus.Running)
        {
            await _notifier.WarningAsync(H["That site is being created right now. Reload the page in a minute to see how it went."]);

            return RedirectToAction(nameof(Index));
        }

        // A site bought with a promise to pay (Pay Later, a bank transfer) is built when the payment arrives. Retrying it
        // would give the buyer a running site before they paid.
        if (job.Status == TenantProvisioningStatus.AwaitingPayment)
        {
            await _notifier.WarningAsync(H["That site is waiting for its payment. It is created as soon as the payment arrives."]);

            return RedirectToAction(nameof(Index));
        }

        // The password is dropped once a job reaches a terminal state, so an abandoned job can't complete however
        // often it is queued. Checked before the job is touched, so refusing leaves it exactly as it was.
        if (!TenantProvisioningJobActions.CanRetry(job))
        {
            await _notifier.WarningAsync(H["This job no longer holds the administrator password, so the site can't be created automatically. Create the site by hand under 'Tenants', then use 'Mark as created'."]);

            return RedirectToAction(nameof(Index));
        }

        // Retrying an abandoned job means an operator believes the cause is fixed, so the attempt counter and
        // the back-off are reset. Without that reset the job would be abandoned again on the next attempt and
        // the retry button would do nothing.
        TenantProvisioningJobActions.PrepareRetry(job);

        if (!await SaveAsync(session, logger, job, before: null))
        {
            return RedirectToAction(nameof(Index));
        }

        var status = await _provisioningService.ProvisionAsync(job.ItemId);

        if (status == TenantProvisioningStatus.Succeeded)
        {
            await _notifier.SuccessAsync(H["The site was created."]);
        }
        else if (status == TenantProvisioningStatus.Running)
        {
            // The sweep, or another server, took the job first.
            await _notifier.InformationAsync(H["That site is being created right now. Reload the page in a minute to see how it went."]);
        }
        else if (status == TenantProvisioningStatus.Abandoned)
        {
            // The subscription the site was bought with has ended.
            await _notifier.WarningAsync(H["The site was not created, and its job was abandoned. The job's error says why. If its customer paid for it, refund them yourself."]);
        }
        else
        {
            await _notifier.WarningAsync(H["The site was not created. The job's error says why, and it is tried again by itself."]);
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Checks again whether a job waiting for its payment is paid for, such as after a Pay Later balance was turned into
    /// an installment plan, and queues it when it is. Only a paid transaction of the site's obligation, or a fully paid
    /// installment plan that replaced it, releases the site; staff can't release an unpaid one from here.
    /// </summary>
    /// <param name="itemId">The provisioning job identifier.</param>
    /// <param name="release">The service that releases a site once it is paid for.</param>
    /// <param name="session">The database session, committed here to know that the job was saved.</param>
    /// <param name="logger">The logger.</param>
    [HttpPost]
    public async Task<IActionResult> ReleasePaid(string itemId, [FromServices] TenantProvisioningPaymentRelease release, [FromServices] ISession session, [FromServices] ILogger<TenantProvisioningAdminController> logger)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var job = string.IsNullOrEmpty(itemId) ? null : await _jobStore.FindByIdAsync(itemId);

        if (job is null)
        {
            return NotFound();
        }

        if (!TenantProvisioningJobActions.CanReleasePaid(job))
        {
            await _notifier.WarningAsync(H["Only a job waiting for its payment can be checked for it."]);

            return RedirectToAction(nameof(Index));
        }

        var before = job.Status;

        switch (await release.ReleaseByStaffAsync(job))
        {
            case SiteReleaseResult.Abandoned:
                if (await SaveAsync(session, logger, job, before))
                {
                    await _notifier.WarningAsync(H["The subscription this site was bought with has ended, so the site was abandoned."]);
                }

                return RedirectToAction(nameof(Index));

            case SiteReleaseResult.AbandonedWithIssue:
                if (await SaveAsync(session, logger, job, before))
                {
                    await _notifier.WarningAsync(H["The subscription this site was bought with has ended, so the site was abandoned. Nothing was refunded: refund its customer yourself. 'Payment issues' lists the site when the Transactions feature is on."]);
                }

                return RedirectToAction(nameof(Index));

            case SiteReleaseResult.IssueNotRecorded:
                await _notifier.ErrorAsync(H["The subscription this site was bought with has ended, and its customer's refund could not be recorded. Try again."]);

                return RedirectToAction(nameof(Index));

            case SiteReleaseResult.NotPaid:
                await _notifier.WarningAsync(H["No payment for this site was found. Record the payment on the site's transaction, or wait until its installment plan is paid, and the site is created then."]);

                return RedirectToAction(nameof(Index));
        }

        if (!await SaveAsync(session, logger, job, before))
        {
            return RedirectToAction(nameof(Index));
        }

        var status = await _provisioningService.ProvisionAsync(job.ItemId);

        if (status == TenantProvisioningStatus.Succeeded)
        {
            await _notifier.SuccessAsync(H["The payment was found and the site was created."]);
        }
        else if (status == TenantProvisioningStatus.Running)
        {
            await _notifier.InformationAsync(H["The payment was found and the site is being created right now. Reload the page in a minute to see how it went."]);
        }
        else
        {
            await _notifier.WarningAsync(H["The payment was found, but the site was not created yet. The job's error says why, and it is tried again by itself."]);
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Gives up a job that waits for its payment, such as an order the buyer will never pay, or one whose site was refused,
    /// so the name, prefix and hosts held for its site are free for another purchase. A payment issue asks staff to refund
    /// what was paid for it, now or later. A site that waits for its payment and is paid for is queued instead.
    /// </summary>
    /// <param name="itemId">The provisioning job identifier.</param>
    /// <param name="release">The service that releases, or gives up, a site.</param>
    /// <param name="session">The database session, committed here to know that the job was saved.</param>
    /// <param name="logger">The logger.</param>
    [HttpPost]
    public async Task<IActionResult> Abandon(string itemId, [FromServices] TenantProvisioningPaymentRelease release, [FromServices] ISession session, [FromServices] ILogger<TenantProvisioningAdminController> logger)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var job = string.IsNullOrEmpty(itemId) ? null : await _jobStore.FindByIdAsync(itemId);

        if (job is null)
        {
            return NotFound();
        }

        var before = job.Status;
        var result = TenantProvisioningJobActions.CanAbandon(job) ? await release.AbandonByStaffAsync(job) : SiteAbandonResult.NotAllowed;

        if (result is SiteAbandonResult.Abandoned or SiteAbandonResult.AbandonedWithIssue or SiteAbandonResult.Queued && !await SaveAsync(session, logger, job, before))
        {
            return RedirectToAction(nameof(Index));
        }

        switch (result)
        {
            case SiteAbandonResult.Abandoned:
                await _notifier.SuccessAsync(H["The site was abandoned. If it was sold with a subscription, cancel that too."]);
                break;

            case SiteAbandonResult.AbandonedWithIssue:
                await _notifier.WarningAsync(H["The site was abandoned. Nothing was refunded: refund its customer yourself. 'Payment issues' lists the site when the Transactions feature is on. If it was sold with a subscription, cancel that too."]);
                break;

            case SiteAbandonResult.Queued:
                await _notifier.WarningAsync(H["The site was not abandoned, because it is paid for. It is created within a few minutes."]);
                break;

            case SiteAbandonResult.SiteExists:
                await _notifier.WarningAsync(H["The site was not abandoned, because it exists. If it is this customer's site, use 'Mark as created'. If it isn't, remove that site first."]);
                break;

            case SiteAbandonResult.IssueNotRecorded:
                await _notifier.ErrorAsync(H["The site was not abandoned, because its customer's refund could not be recorded. Try again."]);
                break;

            default:
                await _notifier.WarningAsync(H["Only a job that waits for its payment or needs attention can be abandoned."]);
                break;
        }

        if (result is SiteAbandonResult.Abandoned or SiteAbandonResult.AbandonedWithIssue && await release.FindTenantAsync(job) is { } tenant)
        {
            await _notifier.WarningAsync(tenant.IsUninitialized()
                ? H["An earlier setup of the site failed and left the tenant '{0}'. Its name, prefix and domains stay taken until you remove it under 'Tenants'.", job.TenantName]
                : H["A site named '{0}' exists. If it was made for this customer, use 'Mark as created', or remove it under 'Tenants'.", job.TenantName]);
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Closes a job that was abandoned or needs attention and whose site an operator created by hand, so the customer sees
    /// it as ready.
    /// </summary>
    /// <param name="itemId">The provisioning job identifier.</param>
    /// <param name="siteUrl">The address of the site, shown to the customer on their sites page.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="followUp">Links the site to the subscription it was sold with, and saves the job.</param>
    /// <param name="session">The database session, committed here to know that the job was saved.</param>
    [HttpPost]
    public async Task<IActionResult> MarkCreated(
        string itemId,
        string siteUrl,
        [FromServices] IClock clock,
        [FromServices] TenantProvisioningFollowUp followUp,
        [FromServices] ISession session)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var managesTenants = await _authorizationService.AuthorizeAsync(User, TenantPermissions.ManageTenants);
        var job = string.IsNullOrEmpty(itemId) ? null : await _jobStore.FindByIdAsync(itemId);

        if (job is null)
        {
            return NotFound();
        }

        if (!TenantProvisioningJobActions.CanMarkCreated(job))
        {
            await _notifier.WarningAsync(H["Only a job that was abandoned or needs attention can be marked as created. Retry the others instead."]);

            return RedirectToAction(nameof(Index));
        }

        if (!string.IsNullOrWhiteSpace(siteUrl) && !TenantProvisioningJobActions.IsSiteAddress(siteUrl))
        {
            await _notifier.ErrorAsync(H["Give the full address of the site, such as https://example.com, or a path of your own site, such as /bluebird. You can also leave it empty."]);

            return RedirectToAction(nameof(Index));
        }

        if (await followUp.NeedsSiteAddressAsync(job, siteUrl, Request.Host.Host, HttpContext.RequestAborted))
        {
            await _notifier.ErrorAsync(H["Give the address of this customer's own site. A tenant that this job didn't create has that address, or the name '{0}'. For a site of this store, its path is enough.", job.TenantName]);

            return RedirectToAction(nameof(Index));
        }

        if (!managesTenants && await followUp.IsSiteOfAnotherOriginAsync(job, siteUrl, Request.Host.Host))
        {
            await _notifier.ErrorAsync(H["The site at that address was not created by this job. Somebody who can manage tenants has to mark the job as created."]);

            return RedirectToAction(nameof(Index));
        }

        TenantProvisioningJobActions.MarkCreated(job, siteUrl, clock.UtcNow);

        var link = await followUp.SaveHandMadeSiteAsync(job, Request.Host.Host, session, HttpContext.RequestAborted);

        if (link == HandMadeSiteLink.NotSaved)
        {
            await _notifier.ErrorAsync(H["The job could not be saved. The log has the error. Try again."]);

            return RedirectToAction(nameof(Index));
        }

        if (link == HandMadeSiteLink.SiteNotFound)
        {
            await _notifier.WarningAsync(H["No site of this purchase was found at that address, so it isn't linked to the subscription. It won't be suspended if the customer stops paying: suspend it yourself when that happens."]);
        }

        if (link == HandMadeSiteLink.StateNotChanged)
        {
            await _notifier.WarningAsync(H["The site is linked to the subscription, but it could not be suspended or enabled as the subscription asks. Do that under 'Tenants'."]);
        }

        if (link == HandMadeSiteLink.SiteDisabled)
        {
            await _notifier.WarningAsync(H["The site is disabled. It stays off until you enable it under 'Tenants'."]);
        }

        await _notifier.SuccessAsync(H["The job was marked as created."]);

        return RedirectToAction(nameof(Index));
    }

    // Saves the job before staff are told what came of it, and tells them when it could not be saved, such as when the hourly
    // check had the job at the same moment. An error that something else only logged cancels the session, which then saves
    // nothing and doesn't say so. A retry gives no status to compare: it leaves a queued job queued, and nothing runs before it
    // that could cancel the session.
    private async Task<bool> SaveAsync(ISession session, ILogger logger, TenantProvisioningJob job, TenantProvisioningStatus? before)
    {
        try
        {
            await _jobStore.UpdateAsync(job);
            await session.SaveChangesAsync();

            // Any other status than before: a site that was just queued can be on its way already.
            if (before is null || (await _jobStore.FindByIdAsync(job.ItemId) is { } saved && saved.Status != before))
            {
                return true;
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The provisioning job '{JobId}' could not be saved.", job.ItemId);

            await session.CancelAsync();
        }

        await _notifier.ErrorAsync(H["The job could not be saved. It may have changed in the meantime: look at it again, then retry. The log has the error."]);

        return false;
    }
}
