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
/// Payroll › Management › Tipped occupations: the occupations whose tips qualify.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.UnitedStates)]
public sealed class TippedOccupationsController : CatalogAdminController<TippedOccupation>
{
    public TippedOccupationsController(
        ITippedOccupationManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<TippedOccupation> displayManager,
        INotifier notifier,
        IHtmlLocalizer<TippedOccupationsController> htmlLocalizer,
        IStringLocalizer<TippedOccupationsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => PayrollPermissions.ManagePaySetup;

    protected override LocalizedString CreateDisplayName
        => S["Tipped occupation"];

    protected override LocalizedString NewDisplayName
        => S["New tipped occupation"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The tipped occupation has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The tipped occupation has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The tipped occupation has been removed."];

    /// <inheritdoc/>
    protected override string GetName(TippedOccupation entry)
        => entry.Code;

    /// <inheritdoc/>
    protected override IEnumerable<TippedOccupation> OrderAll(IEnumerable<TippedOccupation> entries)
        => entries.OrderBy(entry => entry.Code, StringComparer.Ordinal);

    [Admin("payroll/tipped-occupations", "TippedOccupationsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("payroll/tipped-occupations/create", "TippedOccupationsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payroll/tipped-occupations/create", "TippedOccupationsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("payroll/tipped-occupations/edit/{id}", "TippedOccupationsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("payroll/tipped-occupations/edit/{id}", "TippedOccupationsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("payroll/tipped-occupations/delete/{id}", "TippedOccupationsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
