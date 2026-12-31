using CrestApps.OrchardCore.Subscriptions.Core.Services;
using System.Security.Claims;
using CrestApps.OrchardCore.Commerce;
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
        [FromServices] IShapeFactory shapeFactory)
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

        return View(new TenantProvisioningListViewModel
        {
            Jobs = page,
            List = new AdminListContext<CustomerSite>
            {
                Source = page.Select(job => new CustomerSite(job)).ToArray(),
                Pager = await shapeFactory.PagerAsync(pager, jobs.Length, new RouteData()),
            },
        });
    }
}

/// <summary>
/// The administration view of every site being built, including the ones that need a person.
/// </summary>
/// <remarks>
/// A job that has been abandoned means somebody paid and did not get their site. That is the one state in
/// this module that cannot be resolved automatically, so it needs a screen where an operator can see it and
/// retry once they have fixed whatever caused it.
/// </remarks>
[Feature(SubscriptionConstants.Features.Tenants)]
[Admin("provisioning/{action}/{itemId?}", "TenantProvisioning{action}")]
public sealed class TenantProvisioningAdminController : Controller
{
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
    /// <param name="status">The status to show, or <see langword="null"/> for every status.</param>
    /// <param name="pagerParameters">The page to show.</param>
    /// <param name="pagerOptions">The site's pager options.</param>
    /// <param name="shapeFactory">The shape factory the pager is built with.</param>
    /// <param name="displayText">The labels for stored statuses.</param>
    /// <param name="siteService">The site service, which holds the onboarding settings.</param>
    [Admin("provisioning", "TenantProvisioningIndex")]
    public async Task<IActionResult> Index(
        TenantProvisioningStatus? status,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] SubscriptionDisplayText displayText,
        [FromServices] ISiteService siteService)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        // An upgraded store that never sold a site on a prefix of its own address keeps that off, and so may have nowhere
        // for a sold site to answer; the operator is told here, where they watch sales.
        if (!(await siteService.GetSettingsAsync<SubscriptionOnboardingSettings>()).GivesSoldSitesAnAddress())
        {
            await _notifier.WarningAsync(H["A sold site has nowhere to answer unless its buyer enters a domain of their own, so other purchases are refused. Set a base domain, or turn on selling sites on a prefix of this site's own address, under Settings, Subscriptions, Tenant onboarding."]);
        }

        var jobs = (await _jobStore.GetAllAsync())
            .Where(job => !status.HasValue || job.Status == status.Value)
            .OrderByDescending(job => job.CreatedUtc)
            .ToArray();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var routeData = new RouteData();

        if (status.HasValue)
        {
            routeData.Values.TryAdd(nameof(status), status.Value);
        }

        var statuses = new List<SelectListItem> { new(H["Any status"].Value, string.Empty, !status.HasValue) };
        statuses.AddRange(Enum.GetValues<TenantProvisioningStatus>().Select(value => new SelectListItem(displayText.ProvisioningStatusName(value), value.ToString(), status == value)));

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
    [HttpPost]
    public async Task<IActionResult> Retry(string itemId)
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

        await _jobStore.UpdateAsync(job);

        var status = await _provisioningService.ProvisionAsync(job.ItemId);

        if (status == TenantProvisioningStatus.Succeeded)
        {
            await _notifier.SuccessAsync(H["The site was created."]);
        }
        else
        {
            await _notifier.WarningAsync(H["The site was not created. The job is queued for another attempt."]);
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
    [HttpPost]
    public async Task<IActionResult> ReleasePaid(string itemId, [FromServices] TenantProvisioningPaymentRelease release)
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

        if (!await release.TryReleaseAsync(job))
        {
            await _notifier.WarningAsync(H["No payment for this site was found. Record the payment on the site's transaction, or wait until its installment plan is paid, and the site is created then."]);

            return RedirectToAction(nameof(Index));
        }

        var status = await _provisioningService.ProvisionAsync(job.ItemId);

        if (status == TenantProvisioningStatus.Succeeded)
        {
            await _notifier.SuccessAsync(H["The payment was found and the site was created."]);
        }
        else
        {
            await _notifier.WarningAsync(H["The payment was found, but the site was not created yet. The job is queued for another attempt."]);
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Gives up a job that waits for its payment, such as an order the buyer will never pay, so the name, prefix and hosts
    /// held for its site are free for another purchase. A payment that arrives later is recorded as a payment issue for
    /// staff to refund.
    /// </summary>
    /// <param name="itemId">The provisioning job identifier.</param>
    /// <param name="release">The service that releases, or gives up, a site waiting for its payment.</param>
    [HttpPost]
    public async Task<IActionResult> Abandon(string itemId, [FromServices] TenantProvisioningPaymentRelease release)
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

        if (!TenantProvisioningJobActions.CanAbandon(job) || !await release.AbandonAwaitingPaymentAsync(job))
        {
            await _notifier.WarningAsync(H["Only a job waiting for its payment can be abandoned."]);

            return RedirectToAction(nameof(Index));
        }

        await _notifier.SuccessAsync(H["The site was abandoned. Its name is free for another purchase."]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Closes an abandoned job whose site an operator created by hand, so the customer sees it as ready.
    /// </summary>
    /// <param name="itemId">The provisioning job identifier.</param>
    /// <param name="siteUrl">The address of the site, shown to the customer on their sites page.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="followUp">Links the site to the subscription it was sold with.</param>
    /// <param name="session">The database session, committed here to know that the job was saved.</param>
    /// <param name="logger">The logger.</param>
    [HttpPost]
    public async Task<IActionResult> MarkCreated(
        string itemId,
        string siteUrl,
        [FromServices] IClock clock,
        [FromServices] TenantProvisioningFollowUp followUp,
        [FromServices] ISession session,
        [FromServices] ILogger<TenantProvisioningAdminController> logger)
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

        if (!TenantProvisioningJobActions.CanMarkCreated(job))
        {
            await _notifier.WarningAsync(H["Only an abandoned job can be marked as created. Retry the others instead."]);

            return RedirectToAction(nameof(Index));
        }

        TenantProvisioningJobActions.MarkCreated(job, siteUrl, clock.UtcNow);

        var link = await followUp.GrantHandMadeEntitlementAsync(job, Request.Host.Host, HttpContext.RequestAborted);

        var isSaved = false;

        try
        {
            await _jobStore.UpdateAsync(job);
            await session.SaveChangesAsync();

            // A database error while billing was told of the site is only logged. It cancels the session, which then saves
            // nothing and doesn't say so.
            isSaved = (await _jobStore.FindByIdAsync(itemId))?.Status == TenantProvisioningStatus.Succeeded;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The provisioning job '{JobId}' could not be saved as created.", itemId);

            await session.CancelAsync();
        }

        if (!isSaved)
        {
            await _notifier.ErrorAsync(H["The job could not be saved. The log has the error. Try again."]);

            return RedirectToAction(nameof(Index));
        }

        if (link == HandMadeSiteLink.SiteNotFound)
        {
            await _notifier.WarningAsync(H["No site of this purchase was found at that address, so it isn't linked to the subscription. It won't be suspended if the customer stops paying: disable it under Tenants when that happens."]);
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
}
