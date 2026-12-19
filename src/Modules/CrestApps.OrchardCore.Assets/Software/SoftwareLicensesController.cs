using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using YesSql;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// The software license pages under Assets: the list, the editor and delete.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
public sealed class SoftwareLicensesController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly SoftwareLicenseManager _manager;
    private readonly SoftwareLicenseStore _store;
    private readonly IPartyDirectory _parties;
    private readonly ILocalClock _localClock;
    private readonly ISession _session;
    private readonly INotifier _notifier;
    private readonly IDisplayManager<SoftwareLicense> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly AssetExpiryOptions _expiry;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicensesController"/> class.
    /// </summary>
    public SoftwareLicensesController(
        IAuthorizationService authorizationService,
        SoftwareLicenseManager manager,
        SoftwareLicenseStore store,
        IPartyDirectory parties,
        ILocalClock localClock,
        ISession session,
        INotifier notifier,
        IDisplayManager<SoftwareLicense> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IOptions<AssetExpiryOptions> expiry,
        IHtmlLocalizer<SoftwareLicensesController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _manager = manager;
        _store = store;
        _parties = parties;
        _localClock = localClock;
        _session = session;
        _notifier = notifier;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _expiry = expiry.Value;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the licenses, searched by product or number, by account.
    /// </summary>
    /// <param name="form">The search and filters.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The page.</returns>
    [Admin("assets/software-licenses", "SoftwareLicenses")]
    public async Task<IActionResult> Index(SoftwareLicensesListViewModel form, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssetsPermissions.ViewAssets))
        {
            return Forbid();
        }

        var accountId = PartyRef.TryParse(form.Account, out var account) && account.Kind == PartyKinds.Account ? account.Id : null;
        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, page) = await _store.PageAsync(form.Q, accountId, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var names = await _parties.GetNamesAsync(page.Where(license => !string.IsNullOrEmpty(license.AccountId)).Select(license => new PartyRef(PartyKinds.Account, license.AccountId)).Distinct(), HttpContext.RequestAborted);
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        form.List = new AdminListContext<SoftwareLicenseRow>
        {
            Source = [.. page.Select(license => new SoftwareLicenseRow
            {
                License = license,
                AccountName = string.IsNullOrEmpty(license.AccountId) ? null : names.GetValueOrDefault(new PartyRef(PartyKinds.Account, license.AccountId)) ?? license.AccountId,
                Today = today,
                LeadDays = _expiry.LeadDays,
            })],
            Pager = await shapeFactory.PagerAsync(pager, count),
        };

        return View(form);
    }

    /// <summary>
    /// Shows the editor, built by the display drivers of <see cref="SoftwareLicense"/>.
    /// </summary>
    /// <param name="id">The license, or <see langword="null"/> for a new one.</param>
    /// <param name="assetId">An asset a new license is installed on.</param>
    /// <returns>The page.</returns>
    [Admin("assets/software-licenses/edit/{id?}", "SoftwareLicensesEdit")]
    public async Task<IActionResult> Edit(string id, string assetId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssetsPermissions.ManageAssets))
        {
            return Forbid();
        }

        var isNew = string.IsNullOrEmpty(id);
        var item = isNew ? await _manager.NewAsync() : await _manager.FindByIdAsync(id);

        if (item is null)
        {
            return NotFound();
        }

        if (isNew && !string.IsNullOrEmpty(assetId))
        {
            item.AssetIds = [assetId];
        }

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = isNew ? null : item.Product,
            Editor = await _displayManager.BuildEditorAsync(item, _updateModelAccessor.ModelUpdater, isNew),
        });
    }

    /// <summary>
    /// Saves the editor.
    /// </summary>
    /// <param name="id">The license, or <see langword="null"/> for a new one.</param>
    /// <returns>The list, or the editor with its errors.</returns>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("assets/software-licenses/edit/{id?}", "SoftwareLicensesEdit")]
    public async Task<IActionResult> EditPost(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssetsPermissions.ManageAssets))
        {
            return Forbid();
        }

        var isNew = string.IsNullOrEmpty(id);
        var item = isNew ? await _manager.NewAsync() : await _manager.FindByIdAsync(id);

        if (item is null)
        {
            return NotFound();
        }

        var displayName = isNew ? null : item.Product;
        var editor = await _displayManager.UpdateEditorAsync(item, _updateModelAccessor.ModelUpdater, isNew);
        var isValid = await CatalogEntryValidation.ValidateAsync(_manager, item, _updateModelAccessor.ModelUpdater, nameof(SoftwareLicense), HttpContext.RequestAborted);

        if (!isValid || !ModelState.IsValid)
        {
            await _session.CancelAsync();

            return View(new EditCatalogEntryViewModel
            {
                DisplayName = displayName,
                Editor = editor,
            });
        }

        if (isNew)
        {
            await _manager.CreateAsync(item);
        }
        else
        {
            await _manager.UpdateAsync(item);
        }

        await _notifier.SuccessAsync(H["The software license was saved."]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Deletes a license.
    /// </summary>
    /// <param name="id">The license.</param>
    /// <returns>The list.</returns>
    [HttpPost]
    [Admin("assets/software-licenses/delete/{id}", "SoftwareLicensesDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssetsPermissions.ManageAssets))
        {
            return Forbid();
        }

        var item = await _manager.FindByIdAsync(id);

        if (item is null)
        {
            return NotFound();
        }

        await _manager.DeleteAsync(item);
        await _notifier.SuccessAsync(H["The software license was deleted."]);

        return RedirectToAction(nameof(Index));
    }
}
