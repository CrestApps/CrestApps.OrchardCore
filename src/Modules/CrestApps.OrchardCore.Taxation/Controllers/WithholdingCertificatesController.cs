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
/// Commerce &gt; Taxation &gt; Withholding certificates: the forms people claim their withholding on, with their lines. They
/// are payroll tax setup, so the permission of the income tax rules covers them.
/// </summary>
[Admin]
[Feature(TaxationConstants.Feature.IncomeTax)]
public sealed class WithholdingCertificatesController : CatalogAdminController<IncomeTaxCertificate>
{
    public WithholdingCertificatesController(
        IIncomeTaxCertificateManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<IncomeTaxCertificate> displayManager,
        INotifier notifier,
        IHtmlLocalizer<WithholdingCertificatesController> htmlLocalizer,
        IStringLocalizer<WithholdingCertificatesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => TaxationPermissions.ManageIncomeTaxRules;

    protected override LocalizedString CreateDisplayName
        => S["Withholding certificate"];

    protected override LocalizedString NewDisplayName
        => S["New withholding certificate"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The withholding certificate has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The withholding certificate has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The withholding certificate has been removed."];

    /// <inheritdoc/>
    protected override string GetName(IncomeTaxCertificate entry)
        => entry.Name;

    /// <inheritdoc/>
    protected override IEnumerable<IncomeTaxCertificate> OrderAll(IEnumerable<IncomeTaxCertificate> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.EffectiveFrom);

    [Admin("taxation/withholding-certificates", "WithholdingCertificatesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("taxation/withholding-certificates/create", "WithholdingCertificatesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("taxation/withholding-certificates/create", "WithholdingCertificatesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("taxation/withholding-certificates/edit/{id}", "WithholdingCertificatesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("taxation/withholding-certificates/edit/{id}", "WithholdingCertificatesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("taxation/withholding-certificates/delete/{id}", "WithholdingCertificatesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
