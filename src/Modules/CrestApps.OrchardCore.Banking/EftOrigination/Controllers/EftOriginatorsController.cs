using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;
using CrestApps.OrchardCore.Core.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Controllers;

/// <summary>
/// Banking › EFT originators: how the business appears on the bank files each of its accounts sends, and their limits.
/// </summary>
[Admin]
[Feature(EftOriginationConstants.Features.EftOrigination)]
public sealed class EftOriginatorsController : CatalogAdminController<EftOriginatorProfile>
{
    private readonly IEftFileService _files;
    private readonly IDisplayManager<EftFileNumberViewModel> _numberDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    public EftOriginatorsController(
        INamedCatalogManager<EftOriginatorProfile> manager,
        IEftFileService files,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<EftOriginatorProfile> displayManager,
        IDisplayManager<EftFileNumberViewModel> numberDisplayManager,
        INotifier notifier,
        IHtmlLocalizer<EftOriginatorsController> htmlLocalizer,
        IStringLocalizer<EftOriginatorsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
        _files = files;
        _numberDisplayManager = numberDisplayManager;
        _updateModelAccessor = updateModelAccessor;
    }

    protected override Permission ManagePermission
        => EftOriginationPermissions.ManageEftOriginators;

    protected override LocalizedString CreateDisplayName
        => S["EFT originator"];

    protected override LocalizedString NewDisplayName
        => S["New EFT originator"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The EFT originator has been added. Make a test file and send it to your bank before the first real one."];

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

    // It holds the full number of the business's account, so it needs what every bank file needs.
    [HttpPost]
    [Admin("banking/eft-originators/test-file/{id}", "EftOriginatorsTestFile")]
    public async Task<IActionResult> TestFile(string id)
    {
        if (!await AuthorizeAsync() || !await AuthorizationService.AuthorizeAsync(User, EftOriginationPermissions.DownloadEftFiles))
        {
            return Forbid();
        }

        if (await FindAsync(id) is not { } originator)
        {
            return NotFound();
        }

        var result = await _files.CreateTestAsync(originator, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                await Notifier.ErrorAsync(H["{0}", error]);
            }

            return RedirectToAction(nameof(Index));
        }

        Response.Headers.CacheControl = "no-store";

        return File(result.File.Content, result.File.ContentType, result.File.FileName);
    }

    [Admin("banking/eft-originators/file-number/{id}", "EftOriginatorsFileNumber")]
    public async Task<IActionResult> FileNumber(string id)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await FindAsync(id) is not { } originator || await _files.GetNextNumberAsync(originator, HttpContext.RequestAborted) is not { } next)
        {
            return NotFound();
        }

        return View(await NumberEditorAsync(new EftFileNumberViewModel { NextNumber = next }, originator));
    }

    [HttpPost]
    [ActionName(nameof(FileNumber))]
    [Admin("banking/eft-originators/file-number/{id}", "EftOriginatorsFileNumber")]
    public async Task<IActionResult> FileNumberPost(string id, EftFileNumberViewModel model)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await FindAsync(id) is not { } originator)
        {
            return NotFound();
        }

        if (ModelState.IsValid && await _files.SetNextNumberAsync(originator, model.NextNumber, HttpContext.RequestAborted) is { } problem)
        {
            ModelState.AddModelError(nameof(model.NextNumber), problem);
        }

        if (!ModelState.IsValid)
        {
            return View(await NumberEditorAsync(model, originator));
        }

        await Notifier.SuccessAsync(H["The next file of {0} gets the number {1}.", originator.Name, model.NextNumber]);

        return RedirectToAction(nameof(Index));
    }

    // The bank account page links here with its account.
    protected override Task<bool> InitializeNewAsync(EftOriginatorProfile model)
    {
        if (HttpMethods.IsGet(Request.Method) && Request.Query.TryGetValue("bankAccountId", out var bankAccountId))
        {
            model.BankAccountId = bankAccountId.ToString();
        }

        return Task.FromResult(true);
    }

    private async Task<EftOriginatorProfile> FindAsync(string id)
        => string.IsNullOrEmpty(id) ? null : await Manager.FindByIdAsync(id);

    private async Task<EftFileNumberViewModel> NumberEditorAsync(EftFileNumberViewModel model, EftOriginatorProfile originator)
    {
        model.Originator = originator;
        model.LastNumber = await _files.GetLastNumberAsync(originator, HttpContext.RequestAborted);
        model.Editor = await _numberDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return model;
    }
}
