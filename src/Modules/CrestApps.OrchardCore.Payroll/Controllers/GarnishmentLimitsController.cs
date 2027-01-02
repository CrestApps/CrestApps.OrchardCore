using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.Controllers;

/// <summary>
/// Payroll › Management › Garnishment limits: what each kind of order may take from a pay.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.Garnishments)]
public sealed class GarnishmentLimitsController : CatalogAdminController<GarnishmentLimit>
{
    public GarnishmentLimitsController(
        IGarnishmentLimitManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<GarnishmentLimit> displayManager,
        INotifier notifier,
        IHtmlLocalizer<GarnishmentLimitsController> htmlLocalizer,
        IStringLocalizer<GarnishmentLimitsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => PayrollPermissions.ManagePaySetup;

    protected override LocalizedString CreateDisplayName
        => S["Garnishment limit"];

    protected override LocalizedString NewDisplayName
        => S["New garnishment limit"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The garnishment limit has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The garnishment limit has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The garnishment limit has been removed."];

    /// <inheritdoc/>
    protected override string GetName(GarnishmentLimit entry)
        => NameOf(entry, S);

    /// <summary>
    /// Gets what a limit is called: the kind of order it is for.
    /// </summary>
    /// <param name="entry">The limit.</param>
    /// <param name="S">The string localizer of this controller.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(GarnishmentLimit entry, IStringLocalizer S)
        => entry.Type switch
        {
            GarnishmentType.Support => S["Support"],
            GarnishmentType.FederalTaxLevy => S["Federal tax levy"],
            GarnishmentType.StateTaxLevy => S["State tax levy"],
            GarnishmentType.Bankruptcy => S["Bankruptcy"],
            GarnishmentType.StudentLoan => S["Student loan"],
            GarnishmentType.Creditor => S["Creditor"],
            _ => S["Other"],
        };

    /// <inheritdoc/>
    protected override IEnumerable<GarnishmentLimit> OrderAll(IEnumerable<GarnishmentLimit> entries)
        => entries.OrderBy(entry => entry.Priority).ThenByDescending(entry => entry.FirstDay);

    [Admin("payroll/garnishment-limits", "GarnishmentLimitsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("payroll/garnishment-limits/create", "GarnishmentLimitsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payroll/garnishment-limits/create", "GarnishmentLimitsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("payroll/garnishment-limits/edit/{id}", "GarnishmentLimitsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("payroll/garnishment-limits/edit/{id}", "GarnishmentLimitsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("payroll/garnishment-limits/delete/{id}", "GarnishmentLimitsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
