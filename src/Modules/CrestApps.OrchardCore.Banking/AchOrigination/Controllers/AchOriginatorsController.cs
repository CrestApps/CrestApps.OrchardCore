using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Core.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Controllers;

/// <summary>
/// Banking › ACH originators: how the business appears on the bank files each of its accounts sends, and their limits.
/// </summary>
[Admin]
[Feature(AchOriginationConstants.Features.AchOrigination)]
public sealed class AchOriginatorsController : CatalogAdminController<AchOriginatorProfile>
{
    private readonly IAchOriginatedFileStore _files;

    public AchOriginatorsController(
        INamedCatalogManager<AchOriginatorProfile> manager,
        IAchOriginatedFileStore files,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<AchOriginatorProfile> displayManager,
        INotifier notifier,
        IHtmlLocalizer<AchOriginatorsController> htmlLocalizer,
        IStringLocalizer<AchOriginatorsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
        _files = files;
    }

    protected override Permission ManagePermission
        => AchOriginationPermissions.ManageAchOriginators;

    protected override LocalizedString CreateDisplayName
        => S["ACH originator"];

    protected override LocalizedString NewDisplayName
        => S["New ACH originator"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The ACH originator has been added. Send your bank a test file before the first real one."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The ACH originator has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The ACH originator has been removed."];

    // The files it made name it, and their returns count against its rates.
    protected override async Task<bool> CanDeleteAsync(AchOriginatorProfile model)
    {
        if (!await _files.UsesProfileAsync(model.ItemId, HttpContext.RequestAborted))
        {
            return true;
        }

        await Notifier.ErrorAsync(H["{0} made bank files, so it can't be removed. Turn it off instead.", model.Name]);

        return false;
    }

    // The bank account page links here with its account.
    protected override Task<bool> InitializeNewAsync(AchOriginatorProfile model)
    {
        if (HttpMethods.IsGet(Request.Method) && Request.Query.TryGetValue("bankAccountId", out var bankAccountId))
        {
            model.BankAccountId = bankAccountId.ToString();
        }

        return Task.FromResult(true);
    }

    [Admin("banking/ach-originators", "AchOriginatorsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("banking/ach-originators/create", "AchOriginatorsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("banking/ach-originators/create", "AchOriginatorsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("banking/ach-originators/edit/{id}", "AchOriginatorsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("banking/ach-originators/edit/{id}", "AchOriginatorsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("banking/ach-originators/delete/{id}", "AchOriginatorsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
