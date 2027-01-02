using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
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

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Controllers;

/// <summary>
/// Payroll › Management › Local tax codes: how each state's local tax codes are found.
/// </summary>
[Admin]
[Feature(LocalTaxesConstants.Feature)]
public sealed class LocalTaxCodeRulesController : CatalogAdminController<LocalTaxCodeRule>
{
    public LocalTaxCodeRulesController(
        ILocalTaxCodeRuleManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<LocalTaxCodeRule> displayManager,
        INotifier notifier,
        IHtmlLocalizer<LocalTaxCodeRulesController> htmlLocalizer,
        IStringLocalizer<LocalTaxCodeRulesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => PayrollPermissions.ManagePaySetup;

    protected override LocalizedString CreateDisplayName
        => S["Local tax code rule"];

    protected override LocalizedString NewDisplayName
        => S["New local tax code rule"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The local tax code rule has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The local tax code rule has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The local tax code rule has been removed."];

    /// <inheritdoc/>
    protected override string GetName(LocalTaxCodeRule entry)
        => entry.Jurisdiction;

    /// <inheritdoc/>
    protected override IEnumerable<LocalTaxCodeRule> OrderAll(IEnumerable<LocalTaxCodeRule> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenByDescending(entry => entry.FirstDay);

    [Admin("payroll/local-tax-codes", "LocalTaxCodeRulesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("payroll/local-tax-codes/create", "LocalTaxCodeRulesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payroll/local-tax-codes/create", "LocalTaxCodeRulesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("payroll/local-tax-codes/edit/{id}", "LocalTaxCodeRulesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("payroll/local-tax-codes/edit/{id}", "LocalTaxCodeRulesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("payroll/local-tax-codes/delete/{id}", "LocalTaxCodeRulesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
