using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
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

namespace CrestApps.OrchardCore.Taxation.Controllers;

/// <summary>
/// Commerce &gt; Taxation &gt; Expected taxes: the taxes a pay run must have a rule for. They are payroll tax setup, so the
/// permission of the income tax rules covers them.
/// </summary>
[Admin]
[Feature(TaxationConstants.Feature.IncomeTax)]
public sealed class ExpectedTaxesController : CatalogAdminController<IncomeTaxCoverage>
{
    public ExpectedTaxesController(
        IIncomeTaxCoverageManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<IncomeTaxCoverage> displayManager,
        INotifier notifier,
        IHtmlLocalizer<ExpectedTaxesController> htmlLocalizer,
        IStringLocalizer<ExpectedTaxesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => TaxationPermissions.ManageIncomeTaxRules;

    protected override LocalizedString CreateDisplayName
        => S["Expected tax"];

    protected override LocalizedString NewDisplayName
        => S["New expected tax"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The expected tax has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The expected tax has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The expected tax has been removed."];

    /// <inheritdoc/>
    protected override string GetName(IncomeTaxCoverage entry)
        => entry.TaxCode;

    /// <inheritdoc/>
    protected override IEnumerable<IncomeTaxCoverage> OrderAll(IEnumerable<IncomeTaxCoverage> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.TaxCode, StringComparer.Ordinal);

    [Admin("taxation/expected-taxes", "ExpectedTaxesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("taxation/expected-taxes/create", "ExpectedTaxesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("taxation/expected-taxes/create", "ExpectedTaxesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("taxation/expected-taxes/edit/{id}", "ExpectedTaxesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("taxation/expected-taxes/edit/{id}", "ExpectedTaxesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("taxation/expected-taxes/delete/{id}", "ExpectedTaxesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
