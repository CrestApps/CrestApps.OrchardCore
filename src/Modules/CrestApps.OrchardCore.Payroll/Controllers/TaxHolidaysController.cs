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
/// Payroll › Management › Tax holidays: the legal holidays that move a tax deposit.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.Payroll)]
public sealed class TaxHolidaysController : CatalogAdminController<TaxHoliday>
{
    public TaxHolidaysController(
        ITaxHolidayManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<TaxHoliday> displayManager,
        INotifier notifier,
        IHtmlLocalizer<TaxHolidaysController> htmlLocalizer,
        IStringLocalizer<TaxHolidaysController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => PayrollPermissions.ManagePaySetup;

    protected override LocalizedString CreateDisplayName
        => S["Tax holiday"];

    protected override LocalizedString NewDisplayName
        => S["New tax holiday"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The tax holiday has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The tax holiday has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The tax holiday has been removed."];

    /// <inheritdoc/>
    protected override string GetName(TaxHoliday entry)
        => entry.Name;

    /// <inheritdoc/>
    protected override IEnumerable<TaxHoliday> OrderAll(IEnumerable<TaxHoliday> entries)
        => entries.OrderBy(entry => entry.Calendar, StringComparer.Ordinal).ThenBy(entry => entry.Month).ThenBy(entry => entry.Day ?? entry.Week * 7);

    [Admin("payroll/tax-holidays", "TaxHolidaysIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("payroll/tax-holidays/create", "TaxHolidaysCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payroll/tax-holidays/create", "TaxHolidaysCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("payroll/tax-holidays/edit/{id}", "TaxHolidaysEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("payroll/tax-holidays/edit/{id}", "TaxHolidaysEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("payroll/tax-holidays/delete/{id}", "TaxHolidaysDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
