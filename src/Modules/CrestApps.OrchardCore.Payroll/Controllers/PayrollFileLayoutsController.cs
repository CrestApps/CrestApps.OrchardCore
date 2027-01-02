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
/// Payroll › Management › File layouts: the layouts of the agencies' files.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.UnitedStates)]
public sealed class PayrollFileLayoutsController : CatalogAdminController<PayrollFileLayout>
{
    public PayrollFileLayoutsController(
        IPayrollFileLayoutManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<PayrollFileLayout> displayManager,
        INotifier notifier,
        IHtmlLocalizer<PayrollFileLayoutsController> htmlLocalizer,
        IStringLocalizer<PayrollFileLayoutsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => PayrollPermissions.ManagePaySetup;

    protected override LocalizedString CreateDisplayName
        => S["File layout"];

    protected override LocalizedString NewDisplayName
        => S["New file layout"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The file layout has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The file layout has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The file layout has been removed."];

    /// <inheritdoc/>
    protected override string GetName(PayrollFileLayout entry)
        => S["{0} ({1})", entry.Name, entry.File];

    /// <inheritdoc/>
    protected override IEnumerable<PayrollFileLayout> OrderAll(IEnumerable<PayrollFileLayout> entries)
        => entries.OrderBy(entry => entry.Format).ThenBy(entry => entry.File, StringComparer.Ordinal).ThenByDescending(entry => entry.FirstYear);

    [Admin("payroll/file-layouts", "PayrollFileLayoutsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("payroll/file-layouts/create", "PayrollFileLayoutsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payroll/file-layouts/create", "PayrollFileLayoutsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("payroll/file-layouts/edit/{id}", "PayrollFileLayoutsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("payroll/file-layouts/edit/{id}", "PayrollFileLayoutsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("payroll/file-layouts/delete/{id}", "PayrollFileLayoutsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
