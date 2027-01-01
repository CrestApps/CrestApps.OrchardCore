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
/// Payroll › Management › Tax agencies: who payroll taxes are paid to, and when the deposits are due.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.Payroll)]
public sealed class TaxAgenciesController : CatalogAdminController<TaxAgency>
{
    public TaxAgenciesController(
        ITaxAgencyManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<TaxAgency> displayManager,
        INotifier notifier,
        IHtmlLocalizer<TaxAgenciesController> htmlLocalizer,
        IStringLocalizer<TaxAgenciesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => PayrollPermissions.ManagePaySetup;

    protected override LocalizedString CreateDisplayName
        => S["Tax agency"];

    protected override LocalizedString NewDisplayName
        => S["New tax agency"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The tax agency has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The tax agency has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The tax agency has been removed."];

    /// <inheritdoc/>
    protected override string GetName(TaxAgency entry)
        => entry.Name;

    /// <inheritdoc/>
    protected override IEnumerable<TaxAgency> OrderAll(IEnumerable<TaxAgency> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.Code, StringComparer.Ordinal).ThenBy(entry => entry.Name, StringComparer.CurrentCulture);

    [Admin("payroll/tax-agencies", "TaxAgenciesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("payroll/tax-agencies/create", "TaxAgenciesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payroll/tax-agencies/create", "TaxAgenciesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("payroll/tax-agencies/edit/{id}", "TaxAgenciesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("payroll/tax-agencies/edit/{id}", "TaxAgenciesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("payroll/tax-agencies/delete/{id}", "TaxAgenciesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
