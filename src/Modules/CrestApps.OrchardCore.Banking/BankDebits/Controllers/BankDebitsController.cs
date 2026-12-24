using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.BankDebits.ViewModels;
using CrestApps.OrchardCore.Currencies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;

namespace CrestApps.OrchardCore.Banking.BankDebits.Controllers;

/// <summary>
/// Shows the bank debits, puts the waiting ones in a bank file, and records what a person did about one that needs it.
/// </summary>
[Admin]
[Feature(BankDebitsConstants.Features.BankDebits)]
public sealed class BankDebitsController : Controller
{
    private const int MaxProblemsShown = 5;
    private const int MaxWaiting = 5_000;

    private readonly IBankDebitService _debits;
    private readonly IBankDebitStore _store;
    private readonly INamedCatalog<AchOriginatorProfile> _originators;
    private readonly IAuthorizationService _authorizationService;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IDisplayManager<BankDebit> _displayManager;
    private readonly IDisplayManager<BankDebitFileViewModel> _fileDisplayManager;
    private readonly IDisplayManager<BankDebitReviewViewModel> _reviewDisplayManager;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitsController"/> class.
    /// </summary>
    /// <param name="debits">Changes the debits.</param>
    /// <param name="store">The debits.</param>
    /// <param name="originators">The ACH originators.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="displayManager">Shows a debit.</param>
    /// <param name="fileDisplayManager">Shows the form of a bank file.</param>
    /// <param name="reviewDisplayManager">Shows the form of a review.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitsController(
        IBankDebitService debits,
        IBankDebitStore store,
        INamedCatalog<AchOriginatorProfile> originators,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<BankDebit> displayManager,
        IDisplayManager<BankDebitFileViewModel> fileDisplayManager,
        IDisplayManager<BankDebitReviewViewModel> reviewDisplayManager,
        INotifier notifier,
        IHtmlLocalizer<BankDebitsController> htmlLocalizer,
        IStringLocalizer<BankDebitsController> stringLocalizer)
    {
        _debits = debits;
        _store = store;
        _originators = originators;
        _authorizationService = authorizationService;
        _updateModelAccessor = updateModelAccessor;
        _displayManager = displayManager;
        _fileDisplayManager = fileDisplayManager;
        _reviewDisplayManager = reviewDisplayManager;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the debits.
    /// </summary>
    /// <param name="filter">What to show.</param>
    /// <param name="pagerParameters">The page.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("banking/bank-debits", "BankDebitsIndex")]
    public async Task<IActionResult> Index(
        BankDebitsIndexViewModel filter,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ViewBankDebits))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, debits) = await _store.ListPageAsync(
            new BankDebitQuery
            {
                Search = filter.Search,
                Status = Enum.TryParse<BankDebitStatus>(filter.Status, out var status) ? status : null,
                NeedsReview = filter.Status == BankDebitsIndexViewModel.NeedsReview,
                FileId = filter.FileId,
            },
            pager.GetStartIndex(),
            pager.PageSize,
            HttpContext.RequestAborted);
        var routeData = new RouteData();

        foreach (var (key, value) in new[] { ("Search", filter.Search), ("Status", filter.Status), ("FileId", filter.FileId) })
        {
            if (!string.IsNullOrEmpty(value))
            {
                routeData.Values[key] = value;
            }
        }

        filter.CanManage = await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ManageBankDebits);
        filter.List = new AdminListContext<BankDebit>
        {
            Source = debits,
            Pager = (IShape)await shapeFactory.PagerAsync(pager, count, routeData),
            ToolbarActions = await shapeFactory.CreateAsync<BankDebitsFiltersViewModel>("BankDebitsFilters", model =>
            {
                SelectListItem Option(string text, string value) => new(text, value, filter.Status == value);

                model.StatusOptions =
                [
                    new SelectListItem(S["All statuses"], string.Empty),
                    Option(S["Needs a person"], BankDebitsIndexViewModel.NeedsReview),
                    Option(S["Waiting for a file"], nameof(BankDebitStatus.Created)),
                    Option(S["In a file, not sent"], nameof(BankDebitStatus.Batched)),
                    Option(S["Sent to the bank"], nameof(BankDebitStatus.Transmitted)),
                    Option(S["Clearing"], nameof(BankDebitStatus.Settling)),
                    Option(S["Cleared"], nameof(BankDebitStatus.Cleared)),
                    Option(S["Returned"], nameof(BankDebitStatus.Returned)),
                    Option(S["Canceled"], nameof(BankDebitStatus.Canceled)),
                ];
            }),
        };

        return View(filter);
    }

    /// <summary>
    /// Applies the search and the filters.
    /// </summary>
    /// <param name="filter">What to show.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("banking/bank-debits", "BankDebitsIndex")]
    public async Task<IActionResult> IndexFilterPost(BankDebitsIndexViewModel filter)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ViewBankDebits))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            { nameof(filter.Search), filter.Search },
            { nameof(filter.Status), filter.Status },
            { nameof(filter.FileId), filter.FileId },
        });
    }

    /// <summary>
    /// Shows a debit.
    /// </summary>
    /// <param name="id">The debit.</param>
    [Admin("banking/bank-debits/details/{id}", "BankDebitsDetails")]
    public async Task<IActionResult> Details(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ViewBankDebits))
        {
            return Forbid();
        }

        if (await _debits.FindAsync(id, HttpContext.RequestAborted) is not { } debit)
        {
            return NotFound();
        }

        return View(new BankDebitDetailsViewModel
        {
            Debit = debit,
            Shape = await _displayManager.BuildDisplayAsync(debit, _updateModelAccessor.ModelUpdater, OrchardCoreConstants.DisplayType.Detail),
            CanManage = await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ManageBankDebits),
        });
    }

    /// <summary>
    /// Cancels a debit that is in no bank file, also one that waits to be presented again.
    /// </summary>
    /// <param name="id">The debit.</param>
    [HttpPost]
    [Admin("banking/bank-debits/cancel/{id}", "BankDebitsCancel")]
    public async Task<IActionResult> Cancel(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ManageBankDebits))
        {
            return Forbid();
        }

        if (await _debits.FindAsync(id, HttpContext.RequestAborted) is null)
        {
            return NotFound();
        }

        if (await _debits.CancelAsync(id, S["Canceled by the business."], HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The debit is canceled. Nothing is taken from the account."]);
        }
        else
        {
            await _notifier.WarningAsync(H["Only a debit that is in no bank file can be canceled. Mark its file not sent first if the bank does not have it."]);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Shows the form that makes a bank file.
    /// </summary>
    [Admin("banking/bank-debits/file", "BankDebitsFile")]
    public async Task<IActionResult> CreateFile()
    {
        if (!await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ManageBankDebits))
        {
            return Forbid();
        }

        return View(await FileEditorAsync(new BankDebitFileViewModel()));
    }

    /// <summary>
    /// Makes a bank file of the waiting debits.
    /// </summary>
    /// <param name="model">The form.</param>
    [HttpPost]
    [ActionName(nameof(CreateFile))]
    [Admin("banking/bank-debits/file", "BankDebitsFile")]
    public async Task<IActionResult> CreateFilePost(BankDebitFileViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ManageBankDebits))
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(model.OriginatorId))
        {
            ModelState.AddModelError(nameof(model.OriginatorId), S["Choose the ACH originator that collects the money."]);
        }

        if (!ModelState.IsValid)
        {
            return View(await FileEditorAsync(model));
        }

        var result = await _debits.CreateFileAsync(new BankDebitFileRequest { OriginatorId = model.OriginatorId, EffectiveDate = model.EffectiveDate }, HttpContext.RequestAborted);

        if (string.IsNullOrEmpty(result.FileId))
        {
            foreach (var problem in result.Problems.DefaultIfEmpty(S["No debit waits for a bank file for that day."]).Take(MaxProblemsShown))
            {
                ModelState.AddModelError(string.Empty, problem);
            }

            return View(await FileEditorAsync(model));
        }

        await _notifier.SuccessAsync(H.Plural(
            result.Count,
            "The bank file has one debit of {1}. Send it to the bank, or download it.",
            "The bank file has {0} debits of {1} together. Send it to the bank, or download it.",
            CurrencyScale.FormatForDisplay(result.Total, BankDebitsConstants.Currency) + " " + BankDebitsConstants.Currency));

        foreach (var problem in result.Problems.Take(MaxProblemsShown))
        {
            await _notifier.WarningAsync(H["{0}", problem]);
        }

        if (result.Waiting > 0)
        {
            await _notifier.InformationAsync(H.Plural(result.Waiting, "One debit still waits for another file.", "{0} debits still wait for another file."));
        }

        return await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ViewAchFiles)
            ? RedirectToAction("Details", "AchFiles", new { id = result.FileId })
            : RedirectToAction(nameof(Index), new { result.FileId });
    }

    /// <summary>
    /// Shows the form that records what a person did about a debit.
    /// </summary>
    /// <param name="id">The debit.</param>
    [Admin("banking/bank-debits/review/{id}", "BankDebitsReview")]
    public async Task<IActionResult> Review(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ManageBankDebits))
        {
            return Forbid();
        }

        if (await _debits.FindAsync(id, HttpContext.RequestAborted) is not { NeedsReview: true } debit)
        {
            return NotFound();
        }

        return View(await ReviewEditorAsync(new BankDebitReviewViewModel(), debit));
    }

    /// <summary>
    /// Records what a person did about a debit.
    /// </summary>
    /// <param name="id">The debit.</param>
    /// <param name="model">The form.</param>
    [HttpPost]
    [ActionName(nameof(Review))]
    [Admin("banking/bank-debits/review/{id}", "BankDebitsReview")]
    public async Task<IActionResult> ReviewPost(string id, BankDebitReviewViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BankDebitsPermissions.ManageBankDebits))
        {
            return Forbid();
        }

        if (await _debits.FindAsync(id, HttpContext.RequestAborted) is not { NeedsReview: true } debit)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(model.Note))
        {
            ModelState.AddModelError(nameof(model.Note), S["Enter what you did."]);
        }

        if (!ModelState.IsValid)
        {
            return View(await ReviewEditorAsync(model, debit));
        }

        if (await _debits.ReviewAsync(id, model.Note, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The debit is recorded as reviewed."]);
        }
        else
        {
            await _notifier.WarningAsync(H["Someone else is changing it. Try again in a moment."]);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<BankDebitFileViewModel> FileEditorAsync(BankDebitFileViewModel model)
    {
        var waiting = await _store.ListDueAsync(BankDebitStatus.Created, null, MaxWaiting, HttpContext.RequestAborted);

        model.WaitingCount = waiting.Count;
        model.WaitingTotal = waiting.Sum(debit => debit.Amount);
        model.OriginatorOptions =
        [
            new SelectListItem(S["Choose an ACH originator"], string.Empty),
            .. (await _originators.GetAllAsync(HttpContext.RequestAborted))
                .Where(originator => originator.IsEnabled)
                .OrderBy(originator => originator.Name, StringComparer.OrdinalIgnoreCase)
                .Select(originator => new SelectListItem(originator.Name, originator.ItemId, originator.ItemId == model.OriginatorId)),
        ];
        model.Editor = await _fileDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return model;
    }

    private async Task<BankDebitReviewViewModel> ReviewEditorAsync(BankDebitReviewViewModel model, BankDebit debit)
    {
        model.Debit = debit;
        model.Editor = await _reviewDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return model;
    }
}
