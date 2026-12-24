using System.Text;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Controllers;

/// <summary>
/// Banking › ACH returns: the returns and notices of change the bank sent, what they did, and those that wait for a person.
/// </summary>
[Admin]
[Feature(AchOriginationConstants.Features.AchOrigination)]
public sealed class AchReturnsController : Controller
{
    private const int MaxFileBytes = 5 * 1024 * 1024;

    private readonly IAchReturnService _returns;
    private readonly IAchReturnItemStore _items;
    private readonly ISourceAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IDisplayManager<AchReturnsImportViewModel> _importDisplayManager;
    private readonly IDisplayManager<AchReturnReviewViewModel> _reviewDisplayManager;
    private readonly IDisplayManager<AchReturnPaymentViewModel> _paymentDisplayManager;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public AchReturnsController(
        IAchReturnService returns,
        IAchReturnItemStore items,
        ISourceAccessService access,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<AchReturnsImportViewModel> importDisplayManager,
        IDisplayManager<AchReturnReviewViewModel> reviewDisplayManager,
        IDisplayManager<AchReturnPaymentViewModel> paymentDisplayManager,
        INotifier notifier,
        IHtmlLocalizer<AchReturnsController> htmlLocalizer,
        IStringLocalizer<AchReturnsController> stringLocalizer)
    {
        _returns = returns;
        _items = items;
        _access = access;
        _authorizationService = authorizationService;
        _updateModelAccessor = updateModelAccessor;
        _importDisplayManager = importDisplayManager;
        _reviewDisplayManager = reviewDisplayManager;
        _paymentDisplayManager = paymentDisplayManager;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("banking/ach-returns", "AchReturnsIndex")]
    public async Task<IActionResult> Index(
        AchReturnsIndexViewModel filter,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ViewAchFiles))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, items) = await _items.ListPageAsync(
            new AchReturnItemQuery
            {
                Search = filter.Search,
                Kind = Enum.TryParse<AchReturnItemKind>(filter.Kind, out var kind) ? kind : null,
                Status = Enum.TryParse<AchReturnItemStatus>(filter.Status, out var status) ? status : null,
                FileId = filter.FileId,
                Access = await _access.GetFilterAsync(User, SourceAccessLevel.View, HttpContext.RequestAborted),
            },
            pager.GetStartIndex(),
            pager.PageSize,
            HttpContext.RequestAborted);
        var routeData = new RouteData();

        foreach (var (key, value) in new[] { ("Search", filter.Search), ("Kind", filter.Kind), ("Status", filter.Status), ("FileId", filter.FileId) })
        {
            if (!string.IsNullOrEmpty(value))
            {
                routeData.Values[key] = value;
            }
        }

        filter.CanImport = await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns);
        filter.List = new AdminListContext<AchReturnItem>
        {
            Source = items,
            Pager = (IShape)await shapeFactory.PagerAsync(pager, count, routeData),
            ToolbarActions = await shapeFactory.CreateAsync<AchReturnsFiltersViewModel>("AchReturnsFilters", model =>
            {
                model.KindOptions =
                [
                    new SelectListItem(S["All kinds"], string.Empty),
                    new SelectListItem(S["Returns"], nameof(AchReturnItemKind.Return), filter.Kind == nameof(AchReturnItemKind.Return)),
                    new SelectListItem(S["Notices of change"], nameof(AchReturnItemKind.NoticeOfChange), filter.Kind == nameof(AchReturnItemKind.NoticeOfChange)),
                    new SelectListItem(S["Dishonored returns"], nameof(AchReturnItemKind.DishonoredReturn), filter.Kind == nameof(AchReturnItemKind.DishonoredReturn)),
                    new SelectListItem(S["Contested returns"], nameof(AchReturnItemKind.ContestedReturn), filter.Kind == nameof(AchReturnItemKind.ContestedReturn)),
                ];
                model.StatusOptions =
                [
                    new SelectListItem(S["All statuses"], string.Empty),
                    new SelectListItem(S["Waiting to be applied"], nameof(AchReturnItemStatus.Pending), filter.Status == nameof(AchReturnItemStatus.Pending)),
                    new SelectListItem(S["Needs a person"], nameof(AchReturnItemStatus.NeedsReview), filter.Status == nameof(AchReturnItemStatus.NeedsReview)),
                    new SelectListItem(S["No payment found"], nameof(AchReturnItemStatus.Unmatched), filter.Status == nameof(AchReturnItemStatus.Unmatched)),
                    new SelectListItem(S["Applied"], nameof(AchReturnItemStatus.Applied), filter.Status == nameof(AchReturnItemStatus.Applied)),
                    new SelectListItem(S["Reviewed"], nameof(AchReturnItemStatus.Reviewed), filter.Status == nameof(AchReturnItemStatus.Reviewed)),
                ];
            }),
        };

        return View(filter);
    }

    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("banking/ach-returns", "AchReturnsIndex")]
    public async Task<IActionResult> IndexFilterPost(AchReturnsIndexViewModel filter)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ViewAchFiles))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            { nameof(filter.Search), filter.Search },
            { nameof(filter.Kind), filter.Kind },
            { nameof(filter.Status), filter.Status },
            { nameof(filter.FileId), filter.FileId },
        });
    }

    [Admin("banking/ach-returns/import", "AchReturnsImport")]
    public async Task<IActionResult> Import()
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns))
        {
            return Forbid();
        }

        return View(await ImportEditorAsync(new AchReturnsImportViewModel()));
    }

    [HttpPost]
    [ActionName(nameof(Import))]
    [RequestSizeLimit((MaxFileBytes * 2) + (64 * 1024))]
    [Admin("banking/ach-returns/import", "AchReturnsImport")]
    public async Task<IActionResult> ImportPost(AchReturnsImportViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns))
        {
            return Forbid();
        }

        var content = await ReadAsync(model);

        if (!ModelState.IsValid)
        {
            return View(await ImportEditorAsync(model));
        }

        // A notice changes a bank account, so applying one needs the right to manage them too.
        var canApplyNotices = await _authorizationService.AuthorizeAsync(User, BankingPermissions.ManageBankAccounts);

        model.Result = await _returns.ImportAsync(new AchReturnImportRequest
        {
            Content = content,
            FileName = model.File?.FileName,
            ApplyNotices = canApplyNotices && model.ApplyNotices,
            Access = await GetAccessAsync(),
        }, HttpContext.RequestAborted);

        // The file holds account numbers, so what was pasted is not sent back to the page.
        ModelState.Remove(nameof(model.Text));
        model.Text = null;

        return View(await ImportEditorAsync(model));
    }

    [HttpPost]
    [Admin("banking/ach-returns/apply/{id}", "AchReturnsApply")]
    public async Task<IActionResult> Apply(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns)
            || !await _authorizationService.AuthorizeAsync(User, BankingPermissions.ManageBankAccounts))
        {
            return Forbid();
        }

        var item = await _returns.ApplyNoticeAsync(id, await GetAccessAsync(), HttpContext.RequestAborted);

        switch (item)
        {
            case null:
                return NotFound();
            case { Status: AchReturnItemStatus.Applied, Note: { Length: > 0 } note }:
                await _notifier.SuccessAsync(H["{0}", note]);

                break;
            case { Status: AchReturnItemStatus.Applied }:
                await _notifier.SuccessAsync(item switch
                {
                    { NeedsAccountCheck: false } => H["The bank account was corrected. It is still verified."],
                    { AccountStatus: BankAccountStatus.Verified } => H["The bank account was corrected. It is still verified for debits, but the correction was imported by hand: set it to unverified and check it again before money goes to it."],
                    { AccountStatus: BankAccountStatus.Unverified } => H["The bank account was corrected. It is unverified now: check it before money goes to it."],
                    _ => H["The bank account was corrected. It is not verified, so no money goes to it."],
                });

                break;
            case { Status: AchReturnItemStatus.Pending }:
                await _notifier.WarningAsync(H["Someone else is changing it. Try again in a moment."]);

                break;
            default:
                await _notifier.WarningAsync(H["The bank account was not changed. {0}", item.Note]);

                break;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Admin("banking/ach-returns/retry/{id}", "AchReturnsRetry")]
    public async Task<IActionResult> Retry(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns))
        {
            return Forbid();
        }

        var item = await _returns.RetryAsync(id, await GetAccessAsync(), HttpContext.RequestAborted);

        if (item is null)
        {
            return NotFound();
        }

        if (item.Status == AchReturnItemStatus.Applied)
        {
            await _notifier.SuccessAsync(H["The payment is marked returned."]);
        }
        else if (item.Status == AchReturnItemStatus.Pending)
        {
            await _notifier.SuccessAsync(H["The notice of change is matched to its payment and waits to be applied."]);
        }
        else
        {
            await _notifier.WarningAsync(H["Nothing was changed. {0}", item.Note ?? string.Empty]);
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Shows what the bank's return says next to the payments with its trace number, for a person to say which it is about.
    /// </summary>
    /// <param name="id">The return.</param>
    [Admin("banking/ach-returns/apply-to-payment/{id}", "AchReturnsApplyToPayment")]
    public async Task<IActionResult> ApplyToPayment(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } item)
        {
            return NotFound();
        }

        var model = new AchReturnPaymentViewModel { Item = item, Payments = await ListPaymentsAsync(id) };

        if (model.Payments.Count == 0)
        {
            await _notifier.WarningAsync(H["No payment you may act on is left for this return. Settle the return once you know what it is about."]);

            return RedirectToAction(nameof(Index));
        }

        // The person chooses among several; the only one is chosen already.
        model.OwnerId = model.Payments.Count == 1 ? model.Payments[0].OwnerId : null;

        return View(await PaymentEditorAsync(model));
    }

    [HttpPost]
    [ActionName(nameof(ApplyToPayment))]
    [Admin("banking/ach-returns/apply-to-payment/{id}", "AchReturnsApplyToPayment")]
    public async Task<IActionResult> ApplyToPaymentPost(string id, AchReturnPaymentViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } item)
        {
            return NotFound();
        }

        if (string.IsNullOrEmpty(model.OwnerId))
        {
            ModelState.AddModelError(nameof(model.OwnerId), S["Choose the payment that came back."]);
        }
        else
        {
            var result = await _returns.ApplyToPaymentAsync(id, model.OwnerId, await GetAccessAsync(), HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The payment is marked returned."]);

                return RedirectToAction(nameof(Index));
            }

            item = result.Item ?? item;
            ModelState.AddModelError(string.Empty, result.Message);
        }

        model.Item = item;
        model.Payments = await ListPaymentsAsync(id);

        return View(await PaymentEditorAsync(model));
    }

    [Admin("banking/ach-returns/review/{id}", "AchReturnsReview")]
    public async Task<IActionResult> Review(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } item)
        {
            return NotFound();
        }

        var model = new AchReturnReviewViewModel
        {
            Item = item,
            Payments = await _returns.ListHeldPaymentsAsync(id, await GetAccessAsync(), HttpContext.RequestAborted),
        };

        if (IsSettled(item, model.Payments))
        {
            await _notifier.WarningAsync(item.Status == AchReturnItemStatus.Applied
                ? H["It was settled already."]
                : H["It is reviewed, and no payment you may act on waits for it."]);

            return RedirectToAction(nameof(Index));
        }

        return View(await ReviewEditorAsync(model));
    }

    [HttpPost]
    [ActionName(nameof(Review))]
    [Admin("banking/ach-returns/review/{id}", "AchReturnsReview")]
    public async Task<IActionResult> ReviewPost(string id, AchReturnReviewViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } item)
        {
            return NotFound();
        }

        var access = await GetAccessAsync();

        model.NotReturned ??= [];
        model.Payments = await _returns.ListHeldPaymentsAsync(id, access, HttpContext.RequestAborted);

        if (IsSettled(item, model.Payments))
        {
            await _notifier.WarningAsync(item.Status == AchReturnItemStatus.Applied
                ? H["It was settled already."]
                : H["It is reviewed, and no payment you may act on waits for it."]);

            return RedirectToAction(nameof(Index));
        }

        if (string.IsNullOrWhiteSpace(model.Note))
        {
            ModelState.AddModelError(nameof(model.Note), S["Enter what you found out or did."]);
        }

        // Looking at a return is not an answer: its payment stays open until someone says what became of it.
        if (model.Payments.Count > 0 && model.NotReturned.Count == 0)
        {
            ModelState.AddModelError(nameof(model.NotReturned), S["Tick the payment the bank says was not returned. If it came back, apply the return to it."]);
        }

        if (ModelState.IsValid)
        {
            if (model.NotReturned.Count == 0)
            {
                if (await _returns.ReviewAsync(id, model.Note, access, HttpContext.RequestAborted))
                {
                    await _notifier.SuccessAsync(H["It is recorded as reviewed."]);
                }
                else
                {
                    await _notifier.WarningAsync(H["It was not changed. Someone settled it already, or it waits for someone who may see its payment."]);
                }

                return RedirectToAction(nameof(Index));
            }

            var result = await _returns.ConfirmNotReturnedAsync(id, [.. model.NotReturned], model.Note, access, HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H.Plural(model.NotReturned.Count, "The payment is recorded as not returned.", "{0} payments are recorded as not returned."));

                return RedirectToAction(nameof(Index));
            }

            item = result.Item ?? item;
            ModelState.AddModelError(string.Empty, result.Message);
            model.Payments = await _returns.ListHeldPaymentsAsync(id, access, HttpContext.RequestAborted);
        }

        model.Item = item;

        return View(await ReviewEditorAsync(model));
    }

    // One reviewed by someone who said nothing about its payment is still open for whoever may see the payment.
    private static bool IsSettled(AchReturnItem item, IReadOnlyList<AchOriginatedEntry> payments)
        => item.Status == AchReturnItemStatus.Applied || (item.Status == AchReturnItemStatus.Reviewed && payments.Count == 0);

    private async Task<string> ReadAsync(AchReturnsImportViewModel model)
    {
        if (model.File is { Length: > 0 })
        {
            if (model.File.Length > MaxFileBytes)
            {
                ModelState.AddModelError(nameof(model.File), S["The file is larger than 5 MB."]);

                return null;
            }

            using var reader = new StreamReader(model.File.OpenReadStream(), Encoding.ASCII);

            return await reader.ReadToEndAsync(HttpContext.RequestAborted);
        }

        if (string.IsNullOrWhiteSpace(model.Text))
        {
            ModelState.AddModelError(nameof(model.File), S["Choose the file your bank sent, or paste its text."]);

            return null;
        }

        return model.Text;
    }

    private async Task<AchReturnsImportViewModel> ImportEditorAsync(AchReturnsImportViewModel model)
    {
        model.CanApplyNotices = await _authorizationService.AuthorizeAsync(User, BankingPermissions.ManageBankAccounts);
        model.Editor = await _importDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return model;
    }

    private async Task<IReadOnlyList<AchOriginatedEntry>> ListPaymentsAsync(string id)
        => await _returns.ListPaymentsAsync(id, await GetAccessAsync(), HttpContext.RequestAborted);

    private Task<SourceAccessFilter> GetAccessAsync()
        => _access.GetFilterAsync(User, SourceAccessLevel.Manage, HttpContext.RequestAborted);

    private async Task<AchReturnPaymentViewModel> PaymentEditorAsync(AchReturnPaymentViewModel model)
    {
        model.Editor = await _paymentDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return model;
    }

    private async Task<AchReturnReviewViewModel> ReviewEditorAsync(AchReturnReviewViewModel model)
    {
        model.CanApply = model.Item.Kind == AchReturnItemKind.Return && !model.Item.CanRetry && model.Payments.Count > 0;
        model.Editor = await _reviewDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return model;
    }

    private async Task<AchReturnItem> FindManagedAsync(string id)
    {
        if (string.IsNullOrEmpty(id) || await _items.FindByIdAsync(id, HttpContext.RequestAborted) is not { } item)
        {
            return null;
        }

        return (await GetAccessAsync()).Allows(item.SourceKind, item.AccessScope) ? item : null;
    }
}
