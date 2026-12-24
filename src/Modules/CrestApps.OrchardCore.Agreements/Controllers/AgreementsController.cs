using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Billing;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.Core.Services;
using QueryContext = CrestApps.Core.Models.QueryContext;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Locking.Distributed;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Security.Permissions;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Controllers;

/// <summary>
/// The admin pages of agreements: the list and the editor, which other modules extend with their own terms.
/// </summary>
[Admin]
public sealed class AgreementsController : CatalogAdminController<Agreement>
{
    private const string IndexRoute = "agreements";
    private const string IndexRouteName = "AgreementsIndex";

    private readonly IAgreementTypeManager _types;
    private readonly IAgreementAccessService _access;
    private readonly IEnumerable<IAgreementPartDescriber> _parts;
    private readonly ISession _session;
    private readonly SiteCalendar _siteCalendar;

    private string _siteTimeZoneId;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementsController"/> class.
    /// </summary>
    public AgreementsController(
        ICatalogManager<Agreement> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<Agreement> displayManager,
        INotifier notifier,
        IAgreementTypeManager types,
        IAgreementAccessService access,
        IEnumerable<IAgreementPartDescriber> parts,
        ISession session,
        SiteCalendar siteCalendar,
        IHtmlLocalizer<AgreementsController> htmlLocalizer,
        IStringLocalizer<AgreementsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
        _types = types;
        _access = access;
        _parts = parts;
        _session = session;
        _siteCalendar = siteCalendar;
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => AgreementsPermissions.ManageAgreements;

    /// <summary>
    /// Gets the permission that opens the list: anyone who may see agreements, each user within their scope (plan
    /// 16.2). Changing an agreement still needs <see cref="AgreementsPermissions.ManageAgreements"/>.
    /// </summary>
    protected override Permission ViewPermission
        => AgreementsPermissions.ViewAccountAgreements;

    /// <inheritdoc/>
    protected override async Task<QueryContext> CreateListQueryAsync(CatalogEntryOptions options)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return null;
        }

        return new AgreementListQueryContext
        {
            Name = options?.Search,
            AccountIds = scope.All ? null : scope.AccountIds,
        };
    }

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Agreement"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New agreement"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The agreement has been created."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The agreement has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The agreement has been deleted."];

    /// <inheritdoc/>
    protected override string GetName(Agreement entry)
        => string.IsNullOrEmpty(entry.Number) ? entry.Name : entry.Number + " " + entry.Name;

    /// <inheritdoc/>
    protected override void SetName(Agreement entry, string name)
        => entry.Name = name;

    /// <inheritdoc/>
    protected override async Task<bool> InitializeNewAsync(Agreement model)
    {
        // "New Agreement" from a type starts from its template.
        if (Request.Query.TryGetValue("typeId", out var typeId) && !string.IsNullOrWhiteSpace(typeId) && await _types.FindByIdAsync(typeId.ToString().Trim()) is { } type)
        {
            AgreementTypeService.Apply(type, model);
        }

        if (Request.Query.TryGetValue("accountId", out var accountId) && !string.IsNullOrWhiteSpace(accountId))
        {
            model.AccountId = accountId.ToString().Trim();
        }

        return true;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A copy is a new draft agreement with its source's terms and none of its history: no number, no signature, no
    /// notices, no closed periods, no purchases, no billed milestones, no place in a chain of renewals and no part whose
    /// module says that copies don't keep it.
    /// </remarks>
    protected override void InitializeClone(Agreement clone, Agreement source)
    {
        clone.Number = null;

        // It has no closed periods that were counted without one.
        clone.TimeZoneId = string.IsNullOrEmpty(clone.TimeZoneId) ? _siteTimeZoneId : clone.TimeZoneId;
        clone.Status = AgreementStatus.Draft;
        clone.SignedUtc = null;
        clone.CanceledUtc = null;
        clone.Suspensions = [];
        clone.ClosedPeriods = [];
        clone.PeriodsSettled = false;
        clone.LateWorkUntil = null;
        clone.LateAdjustments = [];
        clone.ExpiringNotifiedUtc = null;
        clone.HoursWarnings = new AgreementHoursWarnings();
        clone.EntitlementWarnings = new Dictionary<string, AgreementHoursWarnings>(StringComparer.Ordinal);
        clone.VersionNumber = 1;
        clone.ParentAgreementId = null;
        clone.RenewedById = null;
        clone.Remove<AgreementBillingState>();

        foreach (var entitlement in clone.Entitlements ?? [])
        {
            entitlement.From = null;
            entitlement.Purchases = [];
        }

        clone.Properties?.Remove(nameof(AgreementTopUpState));

        foreach (var part in _parts.Where(part => !part.IsCopied))
        {
            clone.Properties?.Remove(part.PartName);
        }

        foreach (var milestone in clone.Milestones ?? [])
        {
            milestone.Status = MilestoneStatus.Pending;
            milestone.BillableItemId = null;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Written now rather than after the response, so a change someone else made meanwhile is told to the user.
    /// </remarks>
    protected override Task OnSavedAsync(Agreement model, bool isNew)
        => _session.SaveChangesAsync(HttpContext.RequestAborted);

    /// <inheritdoc/>
    protected override async Task<bool> CanDeleteAsync(Agreement model)
    {
        if (AgreementEditorRules.CanDelete(model))
        {
            return true;
        }

        await Notifier.WarningAsync(H["Only a draft agreement can be deleted. Cancel {0} instead.", model.Number]);

        return false;
    }

    /// <summary>
    /// Lists the agreements.
    /// </summary>
    [Admin(IndexRoute, IndexRouteName)]
    public Task<IActionResult> Index(
        CatalogEntryOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
        => IndexAsync(options, pagerParameters, pagerOptions, shapeFactory);

    /// <summary>
    /// Applies the list's search.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin(IndexRoute, IndexRouteName)]
    public Task<IActionResult> IndexFilterPost(ListCatalogEntryViewModel model, PagerParameters pagerParameters)
        => IndexFilterPostAsync(model, pagerParameters);

    /// <summary>
    /// Shows the editor of a new agreement.
    /// </summary>
    [Admin("agreements/create", "AgreementsCreate")]
    public async Task<IActionResult> Create(string cloneId = null)
    {
        _siteTimeZoneId = await _siteCalendar.GetTimeZoneIdAsync();

        return await CreateAsync(cloneId);
    }

    /// <summary>
    /// Saves a new agreement.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("agreements/create", "AgreementsCreate")]
    public async Task<IActionResult> CreatePost(string cloneId = null)
    {
        _siteTimeZoneId = await _siteCalendar.GetTimeZoneIdAsync();

        return await CreatePostAsync(cloneId);
    }

    /// <summary>
    /// Shows the editor of an agreement.
    /// </summary>
    [Admin("agreements/edit/{id}", "AgreementsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves an agreement.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("agreements/edit/{id}", "AgreementsEdit")]
    public async Task<IActionResult> EditPost(string id, [FromServices] IDistributedLock locks)
    {
        // Another save or command at the same time is over when this one reads the agreement, and its change is seen.
        await using var locker = await AgreementLock.AcquireAsync(locks, id);

        try
        {
            return await EditPostAsync(id);
        }
        catch (ConcurrencyException)
        {
            await _session.CancelAsync();
            await Notifier.WarningAsync(H["Someone else changed the agreement while you were saving, so your changes weren't saved. Check it and make them again."]);

            return RedirectToAction(nameof(Edit), new { id });
        }
    }

    /// <summary>
    /// Copies an agreement as a draft.
    /// </summary>
    [HttpPost]
    [Admin("agreements/clone/{id}", "AgreementsClone")]
    public async Task<IActionResult> Clone(string id)
    {
        _siteTimeZoneId = await _siteCalendar.GetTimeZoneIdAsync();

        return await ClonePostAsync(id);
    }

    /// <summary>
    /// Deletes a draft agreement.
    /// </summary>
    [HttpPost]
    [Admin("agreements/delete/{id}", "AgreementsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);

    [HttpPost]
    [Admin("agreements/lifecycle/{id}", "AgreementsLifecycle")]
    public async Task<IActionResult> Lifecycle(string id, AgreementAction move, [FromServices] IAgreementLifecycleService lifecycle)
    {
        if (!await AuthorizationService.AuthorizeAsync(User, AgreementsPermissions.ManageAgreements))
        {
            return Forbid();
        }

        var result = await lifecycle.ApplyAsync(id, move);

        if (result.Succeeded)
        {
            await Notifier.SuccessAsync(H["The agreement is now {0}.", result.Agreement.Status]);

            if (result.NoLongerRenews is { } renewed)
            {
                await Notifier.InformationAsync(H["{0} no longer renews on its own. Turn that back on in its Lifecycle card if it should.", renewed.Number]);
            }
        }
        else
        {
            await Notifier.ErrorAsync(H["{0}", string.Join(" ", result.Errors)]);
        }

        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    [Admin("agreements/renew/{id}", "AgreementsRenew")]
    public async Task<IActionResult> Renew(string id, [FromServices] IAgreementRenewalService renewals)
    {
        if (!await AuthorizationService.AuthorizeAsync(User, AgreementsPermissions.RenewAgreements))
        {
            return Forbid();
        }

        var result = await renewals.RenewAsync(id);

        if (!result.Succeeded)
        {
            await Notifier.ErrorAsync(H["{0}", string.Join(" ", result.Errors)]);

            return RedirectToAction(nameof(Edit), new { id });
        }

        await Notifier.SuccessAsync(H["The agreement has been renewed as {0}.", result.Created.Number]);

        return RedirectToAction(nameof(Edit), new { id = result.Created.ItemId });
    }
}
