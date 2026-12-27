using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Core.Controllers;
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

namespace CrestApps.OrchardCore.Banking.EftOrigination.Controllers;

/// <summary>
/// Banking › EFT originators: how the business appears on the bank files each of its accounts sends, and their limits.
/// </summary>
[Admin]
[Feature(DisbursementsConstants.Features.EftDirectDeposit)]
public sealed class EftOriginatorsController : CatalogAdminController<EftOriginatorProfile>
{
    public EftOriginatorsController(
        INamedCatalogManager<EftOriginatorProfile> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<EftOriginatorProfile> displayManager,
        INotifier notifier,
        IHtmlLocalizer<EftOriginatorsController> htmlLocalizer,
        IStringLocalizer<EftOriginatorsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => EftOriginationPermissions.ManageEftOriginators;

    protected override LocalizedString CreateDisplayName
        => S["EFT originator"];

    protected override LocalizedString NewDisplayName
        => S["New EFT originator"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The EFT originator has been added. Send your bank a test file before the first real one."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The EFT originator has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The EFT originator has been removed."];

    [Admin("banking/eft-originators", "EftOriginatorsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("banking/eft-originators/create", "EftOriginatorsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("banking/eft-originators/create", "EftOriginatorsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("banking/eft-originators/edit/{id}", "EftOriginatorsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("banking/eft-originators/edit/{id}", "EftOriginatorsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("banking/eft-originators/delete/{id}", "EftOriginatorsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
