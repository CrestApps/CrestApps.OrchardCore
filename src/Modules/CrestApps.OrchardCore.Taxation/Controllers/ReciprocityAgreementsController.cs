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
/// Commerce &gt; Taxation &gt; Reciprocity agreements: the agreements by which a state leaves the tax on wages to the state a
/// person lives in. They are payroll tax setup, so the permission of the income tax rules covers them.
/// </summary>
[Admin]
[Feature(TaxationConstants.Feature.IncomeTax)]
public sealed class ReciprocityAgreementsController : CatalogAdminController<IncomeTaxReciprocity>
{
    public ReciprocityAgreementsController(
        IIncomeTaxReciprocityManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<IncomeTaxReciprocity> displayManager,
        INotifier notifier,
        IHtmlLocalizer<ReciprocityAgreementsController> htmlLocalizer,
        IStringLocalizer<ReciprocityAgreementsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => TaxationPermissions.ManageIncomeTaxRules;

    protected override LocalizedString CreateDisplayName
        => S["Reciprocity agreement"];

    protected override LocalizedString NewDisplayName
        => S["New reciprocity agreement"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The reciprocity agreement has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The reciprocity agreement has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The reciprocity agreement has been removed."];

    /// <inheritdoc/>
    protected override string GetName(IncomeTaxReciprocity entry)
        => S["{0} for residents of {1}", entry.Work, entry.Home];

    /// <inheritdoc/>
    protected override IEnumerable<IncomeTaxReciprocity> OrderAll(IEnumerable<IncomeTaxReciprocity> entries)
        => entries.OrderBy(entry => entry.Work, StringComparer.Ordinal).ThenBy(entry => entry.Home, StringComparer.Ordinal).ThenBy(entry => entry.EffectiveFrom);

    [Admin("taxation/reciprocity-agreements", "ReciprocityAgreementsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("taxation/reciprocity-agreements/create", "ReciprocityAgreementsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("taxation/reciprocity-agreements/create", "ReciprocityAgreementsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("taxation/reciprocity-agreements/edit/{id}", "ReciprocityAgreementsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("taxation/reciprocity-agreements/edit/{id}", "ReciprocityAgreementsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("taxation/reciprocity-agreements/delete/{id}", "ReciprocityAgreementsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
