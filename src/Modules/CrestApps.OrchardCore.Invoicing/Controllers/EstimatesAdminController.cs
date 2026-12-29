using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Endpoints;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Settings;
using YesSql;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Invoicing.Controllers;

/// <summary>
/// The estimates of the admin: the list, the draft editor, the estimate's page and its actions (send, record the
/// customer's answer, revise, cancel, invoice).
/// </summary>
[Admin("estimates/{action}/{itemId?}", "Estimates{action}")]
[Feature(InvoicingConstants.Features.Estimates)]
public sealed class EstimatesAdminController : Controller
{
    private const string _optionsSearch = "Options.Search";
    private const string _optionsStatus = "Options.Status";
    private const string _submitSend = "send";
    private const string _submitUpdate = "update";

    private readonly IEstimateManager _estimates;
    private readonly IEstimateCommandService _commands;
    private readonly IInvoiceManager _invoices;
    private readonly IDocumentCalculator _calculator;
    private readonly IPartyDirectory _parties;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISession _session;
    private readonly IDisplayManager<EstimateEditViewModel> _editorManager;
    private readonly IDisplayManager<Estimate> _estimateDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public EstimatesAdminController(
        IEstimateManager estimates,
        IEstimateCommandService commands,
        IInvoiceManager invoices,
        IDocumentCalculator calculator,
        IPartyDirectory parties,
        ISiteService siteService,
        ILocalClock localClock,
        IAuthorizationService authorizationService,
        ISession session,
        IDisplayManager<EstimateEditViewModel> editorManager,
        IDisplayManager<Estimate> estimateDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IHtmlLocalizer<EstimatesAdminController> htmlLocalizer,
        IStringLocalizer<EstimatesAdminController> stringLocalizer)
    {
        _estimates = estimates;
        _commands = commands;
        _invoices = invoices;
        _calculator = calculator;
        _parties = parties;
        _siteService = siteService;
        _localClock = localClock;
        _authorizationService = authorizationService;
        _session = session;
        _editorManager = editorManager;
        _estimateDisplayManager = estimateDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the estimates, newest first, with a search and a status filter.
    /// </summary>
    [Admin("estimates", "EstimatesIndex")]
    public async Task<IActionResult> Index(
        EstimatesAdminIndexOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ViewEstimates))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var result = await _estimates.PageAsync(pager.Page, pager.PageSize, new EstimateQuery { Search = options.Search, Status = options.Status });

        var routeData = new RouteData();
        AddFilterRouteValues(options, routeData.Values);

        options.Statuses = BuildStatusFilterItems(options.Status);

        var filters = await shapeFactory.CreateAdminListFiltersAsync(
            "Estimates",
            "estimates-filter",
            new AdminListFilter(_optionsStatus, options.Statuses, S["Filter by status"], S["Status"]));

        return View(new EstimatesAdminIndexViewModel
        {
            Options = options,
            CanCreate = await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates),
            List = new AdminListContext<Estimate>
            {
                Source = result.Entries,
                ToolbarActions = filters,
                Pager = await shapeFactory.PagerAsync(pager, result.Count, routeData),
            },
        });
    }

    /// <summary>
    /// Keeps the search and filter in the address when the list's form is submitted.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("estimates", "EstimatesIndex")]
    public async Task<IActionResult> IndexFilterPost(EstimatesAdminIndexOptions options, PagerParameters pagerParameters)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ViewEstimates))
        {
            return Forbid();
        }

        var routeValues = new RouteValueDictionary();
        AddFilterRouteValues(options, routeValues);

        if (pagerParameters.PageSize.HasValue)
        {
            routeValues.TryAdd("pageSize", pagerParameters.PageSize.Value);
        }

        return RedirectToAction(nameof(Index), routeValues);
    }

    /// <summary>
    /// Opens a new draft, with the defaults of the invoicing settings, for a customer when one is given.
    /// </summary>
    public async Task<IActionResult> Create(string billTo)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        var settings = await GetSettingsAsync();
        var estimate = await _estimates.NewAsync();

        estimate.Currency = settings.DefaultCurrency;
        estimate.PricesIncludeTax = settings.PricesIncludeTax;

        if (PartyRef.TryParse(billTo, out var party))
        {
            estimate.BillTo.Party = party;
        }

        var model = new EstimateEditViewModel();
        EstimateDraftEditor.Build(estimate, model);
        model.ItemId = null;

        return View("Edit", await PrepareAsync(model, estimate));
    }

    /// <summary>
    /// Saves a new draft, and sends it when asked.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    public async Task<IActionResult> CreatePost(EstimateEditViewModel model, string submit)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        return await SaveAsync(await _estimates.NewAsync(), model, submit, isNew: true);
    }

    /// <summary>
    /// Opens a draft in the editor. A sent estimate opens its page: it is changed by revising it.
    /// </summary>
    public async Task<IActionResult> Edit(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        var estimate = await FindAsync(itemId);

        if (estimate is null)
        {
            return NotFound();
        }

        if (estimate.Status != EstimateStatus.Draft)
        {
            await WarnNotADraftAsync(estimate);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        var model = new EstimateEditViewModel();
        EstimateDraftEditor.Build(estimate, model);

        return View(await PrepareAsync(model, estimate));
    }

    /// <summary>
    /// Saves a draft, and sends it when asked.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Edit))]
    public async Task<IActionResult> EditPost(string itemId, EstimateEditViewModel model, string submit)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        var estimate = await FindAsync(itemId);

        if (estimate is null)
        {
            return NotFound();
        }

        if (estimate.Status != EstimateStatus.Draft)
        {
            await WarnNotADraftAsync(estimate);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        return await SaveAsync(estimate, model, submit, isNew: false);
    }

    /// <summary>
    /// Shows an estimate as the customer sees it, with its history and actions.
    /// </summary>
    public async Task<IActionResult> Detail(string itemId, [FromServices] IInvoiceDocumentBuilder builder, [FromServices] EstimateShareLinkService links, [FromServices] EstimateSender sender, [FromServices] IEstimateMarginService margins)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ViewEstimates))
        {
            return Forbid();
        }

        var estimate = await FindAsync(itemId);

        if (estimate is null)
        {
            return NotFound();
        }

        var invoices = new List<Invoice>();

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId) is { } invoice)
            {
                invoices.Add(invoice);
            }
        }

        var canClose = true;

        foreach (var handler in HttpContext.RequestServices.GetServices<IEstimateLifecycleHandler>())
        {
            canClose &= await handler.CanCloseAsync(estimate, HttpContext.RequestAborted);
        }

        var invoicedPercents = await _commands.GetInvoicedPercentsAsync(estimate.ItemId, HttpContext.RequestAborted);

        return View(new EstimateDetailViewModel
        {
            Estimate = estimate,
            CanClose = canClose,
            Document = await builder.BuildAsync(estimate, HttpContext.RequestAborted),
            ShareUrl = estimate.Status is EstimateStatus.Sent or EstimateStatus.Accepted or EstimateStatus.Invoiced ? await links.CreateUrlAsync(estimate) : null,
            CanManage = await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates),
            CanEmail = sender.CanSend,
            CanConvertDeposit = (estimate.DepositAmount is > 0m || estimate.DepositPercent is > 0m) && !invoices.Any(invoice => invoice.Kind == InvoiceKind.Prepayment && invoice.Status != InvoiceStatus.Void),
            Invoices = invoices,
            InvoicedPercents = invoicedPercents,
            LinesToInvoice = [.. EstimateOrders.GetLinesToInvoice(estimate, EstimateOrders.GetOrdered(estimate)).Where(line => line.HasAmount)],
            CanSeeCost = await _authorizationService.AuthorizeAsync(User, RatesPermissions.ViewCostRates),
            CanApprove = await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ApproveEstimateMargins),
            ApprovalUrl = await FindPendingApprovalAsync(estimate) is { } pending ? Url.Action("Decide", "ApprovalRequests", new { area = ApprovalsConstants.Features.Approvals, id = pending.ItemId }) : null,
            Margin = await margins.ComputeAsync(estimate, HttpContext.RequestAborted),
            IsApproved = estimate.MarginApproval is { Status: EstimateApprovalStatus.Approved } approval && string.Equals(approval.OfferHash, EstimateOfferHash.Compute(estimate), StringComparison.Ordinal),
            Extensions = await _estimateDisplayManager.BuildDisplayAsync(estimate, _updateModelAccessor.ModelUpdater, OrchardCoreConstants.DisplayType.DetailAdmin),
            Sections = estimate.Status is EstimateStatus.Accepted or EstimateStatus.Invoiced ? await BuildSectionsAsync(estimate, invoicedPercents) : [],
            TargetNames = HttpContext.RequestServices.GetServices<IEstimateConversionTarget>()
                .Select(target => target.Name)
                .Concat(estimate.Conversions.Select(conversion => conversion.Target))
                .Where(target => !string.IsNullOrEmpty(target))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(target => target, HttpContext.RequestServices.GetRequiredService<EstimateConversionTargetNames>().NameOf, StringComparer.OrdinalIgnoreCase),
        });
    }

    /// <summary>
    /// Downloads the estimate's PDF.
    /// </summary>
    public async Task<IActionResult> Pdf(string itemId, [FromServices] IInvoicePdfService pdfService)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ViewEstimates))
        {
            return Forbid();
        }

        var estimate = await FindAsync(itemId);

        if (estimate is null)
        {
            return NotFound();
        }

        var pdf = await pdfService.GetAsync(estimate, HttpContext.RequestAborted);

        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    /// <summary>
    /// Sends the estimate: e-mails it when e-mail is set up, and otherwise only numbers it so its link can be shared.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Send(string itemId, [FromServices] EstimateSender sender)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        if (sender.CanSend)
        {
            var mailed = await sender.SendAsync(itemId, to: null, HttpContext.RequestAborted);

            return await CompleteAsync(mailed, itemId, mailed.Estimate is { } estimate ? H["Estimate {0} was e-mailed to the customer.", estimate.Number] : null);
        }

        var sent = await _commands.SendAsync(itemId, HttpContext.RequestAborted);

        return await CompleteAsync(sent, itemId, sent.Estimate is { } numbered ? H["Estimate {0} is ready to share. E-mail isn't set up, so copy its link below.", numbered.Number] : null);
    }

    /// <summary>
    /// Submits a draft whose margin or discount crosses a threshold for approval.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> SubmitForApproval(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        return await CompleteAsync(await _commands.SubmitForApprovalAsync(itemId, User.Identity?.Name, HttpContext.RequestAborted), itemId, H["The estimate was submitted for approval."]);
    }

    /// <summary>
    /// Approves or rejects an estimate waiting for approval.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> DecideApproval(string itemId, bool approve, string note)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ApproveEstimateMargins))
        {
            return Forbid();
        }

        // An estimate waiting in Approvals is decided there, stage by stage: deciding it here would skip its policy.
        if (await _estimates.FindByIdAsync(itemId, HttpContext.RequestAborted) is { } estimate && await FindPendingApprovalAsync(estimate) is not null)
        {
            await _notifier.WarningAsync(H["The estimate is waiting in Approvals. Decide it on its approval request."]);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        var result = await _commands.DecideApprovalAsync(itemId, approve, User.Identity?.Name, note, HttpContext.RequestAborted);

        return await CompleteAsync(result, itemId, approve ? H["The estimate was approved. It can be sent."] : H["The estimate was rejected and is a draft again."]);
    }

    /// <summary>
    /// Turns a section of an accepted estimate into another record, such as an order or a project, once.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> ConvertSection(string itemId, string sectionId, string target)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        // A target another module runs by itself, such as the agreement of a signed proposal, isn't started here.
        if (HttpContext.RequestServices.GetServices<IEstimateConversionTarget>().Any(candidate => !candidate.CanBeChosen && string.Equals(candidate.Name, target, StringComparison.OrdinalIgnoreCase)))
        {
            return NotFound();
        }

        var result = await _commands.ConvertSectionAsync(itemId, sectionId, target, HttpContext.RequestAborted);

        if (result.Succeeded && result.Conversion is { Status: EstimateConversionStatus.Failed } failed)
        {
            await _notifier.WarningAsync(new LocalizedHtmlString(failed.Error, HtmlEncoder.Default.Encode(failed.Error)));

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        return await CompleteAsync(result, itemId, result.AlreadyDone ? H["This section was converted already."] : H["The section was converted."]);
    }

    /// <summary>
    /// Records that the customer accepted, when they said so outside the site.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Accept(string itemId, string name)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        // The customer accepted somewhere else: the evidence records who on the staff recorded it, not their address.
        var result = await _commands.AcceptAsync(itemId, new EstimateAcceptanceRequest
        {
            Name = name,
            RecordedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Today = await GetTodayAsync(),
        }, HttpContext.RequestAborted);

        return await CompleteAsync(result, itemId, H["The estimate was marked accepted."]);
    }

    /// <summary>
    /// Records that the customer declined.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Decline(string itemId, string reason)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        return await CompleteAsync(await _commands.DeclineAsync(itemId, reason, HttpContext.RequestAborted), itemId, H["The estimate was marked declined."]);
    }

    /// <summary>
    /// Withdraws the estimate.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Cancel(string itemId, string reason)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        return await CompleteAsync(await _commands.CancelAsync(itemId, reason, HttpContext.RequestAborted), itemId, H["The estimate was canceled."]);
    }

    /// <summary>
    /// Starts a revision and opens it in the editor.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Revise(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        var result = await _commands.ReviseAsync(itemId, HttpContext.RequestAborted);

        if (!result.Succeeded || result.Revision is null)
        {
            return await CompleteAsync(result, itemId, success: null);
        }

        await _notifier.SuccessAsync(H["Revision {0} was started. Change it and send it.", result.Revision.Revision]);

        return RedirectToAction(nameof(Edit), new { itemId = result.Revision.ItemId });
    }

    /// <summary>
    /// Turns the estimate into a draft invoice, of the whole of it or of its deposit, and opens it.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Convert(string itemId, EstimateConversion conversion)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates) ||
            !await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageInvoices))
        {
            return Forbid();
        }

        var result = await _commands.ConvertAsync(itemId, conversion, HttpContext.RequestAborted);

        if (!result.Succeeded || result.Invoice is null)
        {
            return await CompleteAsync(result, itemId, success: null);
        }

        await _notifier.SuccessAsync(result.AlreadyDone ? H["This estimate was invoiced already: here is its invoice."] : H["A draft invoice was made from the estimate. Check it and issue it."]);

        return RedirectToAction("Detail", "InvoicesAdmin", new { itemId = result.Invoice.ItemId });
    }

    /// <summary>
    /// Invoices a percent of each line chosen (progress invoicing) on a draft invoice, and opens it.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Progress(string itemId, Dictionary<string, decimal> percents)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates) ||
            !await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageInvoices))
        {
            return Forbid();
        }

        var result = await _commands.InvoiceProgressAsync(itemId, percents ?? [], HttpContext.RequestAborted);

        if (!result.Succeeded || result.Invoice is null)
        {
            return await CompleteAsync(result, itemId, success: null);
        }

        await _notifier.SuccessAsync(H["A draft invoice was made for the part chosen. Check it and issue it."]);

        return RedirectToAction("Detail", "InvoicesAdmin", new { itemId = result.Invoice.ItemId });
    }

    /// <summary>
    /// Deletes a draft.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Delete(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        var estimate = await FindAsync(itemId);

        if (estimate is null)
        {
            return NotFound();
        }

        if (estimate.Status != EstimateStatus.Draft)
        {
            await _notifier.WarningAsync(H["A sent estimate can't be deleted. Cancel it instead."]);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        await _estimates.DeleteAsync(estimate);
        await _notifier.SuccessAsync(H["The draft was deleted."]);

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(Estimate estimate, EstimateEditViewModel model, string submit, bool isNew)
    {
        model.Editor = await _editorManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew);

        EstimateDraftEditor.Apply(model, estimate, await _authorizationService.AuthorizeAsync(User, RatesPermissions.ViewCostRates));

        // The cards other modules add read the draft with what was just typed in it.
        model.Extensions = await _estimateDisplayManager.UpdateEditorAsync(estimate, _updateModelAccessor.ModelUpdater, isNew);

        if (!string.IsNullOrEmpty(estimate.Currency) && estimate.Currency.Length != 3)
        {
            ModelState.AddModelError(nameof(model.Currency), S["The currency must be a three-letter code, such as USD."]);
        }

        if (!string.IsNullOrEmpty(model.BillTo) && estimate.BillTo.Party.IsEmpty)
        {
            ModelState.AddModelError(nameof(model.BillTo), S["Pick who the estimate is for from the list."]);
        }

        await EstimateCalculation.ApplyAsync(_calculator, HttpContext.RequestServices.GetServices<IEstimateLinePricer>(), estimate, await GetSettingsAsync(), issueDate: null, HttpContext.RequestAborted);

        foreach (var error in (await _estimates.ValidateAsync(estimate)).Errors)
        {
            ModelState.AddModelError(error.MemberNames?.FirstOrDefault() ?? string.Empty, error.ErrorMessage);
        }

        if (!ModelState.IsValid)
        {
            EstimateDraftEditor.Build(estimate, model);

            if (isNew)
            {
                model.ItemId = null;
            }

            return View("Edit", await PrepareAsync(model, estimate));
        }

        if (isNew)
        {
            await _estimates.CreateAsync(estimate);
        }
        else
        {
            await _estimates.UpdateAsync(estimate);
        }

        if (string.Equals(submit, _submitUpdate, StringComparison.Ordinal))
        {
            await _notifier.SuccessAsync(H["The draft was saved."]);

            return RedirectToAction(nameof(Edit), new { itemId = estimate.ItemId });
        }

        if (!string.Equals(submit, _submitSend, StringComparison.Ordinal))
        {
            await _notifier.SuccessAsync(H["The draft was saved."]);

            return RedirectToAction(nameof(Detail), new { itemId = estimate.ItemId });
        }

        // Sending reads the draft under its lock, so the draft is written first.
        await _session.SaveChangesAsync(HttpContext.RequestAborted);

        var sent = await _commands.SendAsync(estimate.ItemId, HttpContext.RequestAborted);

        return await CompleteAsync(sent, estimate.ItemId, sent.Estimate is { } numbered ? H["Estimate {0} was sent. Share its link or e-mail it from its page.", numbered.Number] : null);
    }

    private async Task<EstimateEditViewModel> PrepareAsync(EstimateEditViewModel model, Estimate estimate)
    {
        model.LineKinds =
        [
            new(S["Item"], nameof(DocumentLineKind.Item)),
            new(S["Service"], nameof(DocumentLineKind.Service)),
            new(S["Time"], nameof(DocumentLineKind.Time)),
            new(S["Labor"], nameof(DocumentLineKind.Labor)),
            new(S["Recurring"], nameof(DocumentLineKind.Recurring)),
            new(S["Expense"], nameof(DocumentLineKind.Expense)),
            new(S["Fee"], nameof(DocumentLineKind.Fee)),
            new(S["Text"], nameof(DocumentLineKind.Text)),
            new(S["Section heading"], nameof(DocumentLineKind.Section)),
        ];
        model.PartySearchEndpoint = Url.RouteUrl(InvoicePartySearchEndpoints.RouteName);
        model.CanSend = await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates);
        model.Totals ??= estimate.Totals;
        model.QuoteOptions = await BuildQuoteOptionsAsync(estimate);
        model.Extensions ??= await _estimateDisplayManager.BuildEditorAsync(estimate, _updateModelAccessor.ModelUpdater, string.IsNullOrEmpty(model.ItemId));

        if (PartyRef.TryParse(model.BillTo, out var party))
        {
            model.BillToName = await _parties.GetNameAsync(party) ?? model.BillTo;
        }

        model.Editor = await _editorManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: string.IsNullOrEmpty(model.ItemId));

        return model;
    }

    // The sections in the accepted offer, with what they were turned into (and its link, when its kind is a record
    // others can link to) or what can be made of them.
    private async Task<List<EstimateSectionConversionViewModel>> BuildSectionsAsync(Estimate estimate, IReadOnlyDictionary<string, decimal> invoicedPercents)
    {
        var targets = HttpContext.RequestServices.GetServices<IEstimateConversionTarget>().ToList();
        var onNeither = EstimateOrders.GetNeitherOrderedNorInvoiced(estimate, invoicedPercents).Select(section => section.Id).ToHashSet(StringComparer.Ordinal);
        var made = estimate.Conversions
            .Where(conversion => conversion.Status == EstimateConversionStatus.Done)
            .Select(conversion => RecordRef.TryParse(conversion.TargetRef, out var record) ? record : default)
            .Where(record => !record.IsEmpty)
            .ToList();
        var records = made.Count > 0 && HttpContext.RequestServices.GetService<IRecordDirectory>() is { } directory
            ? await directory.GetSummariesAsync(made, HttpContext.RequestAborted)
            : new Dictionary<RecordRef, RecordSummary>();

        return [.. EstimateSections.Of(estimate)
            .Where(section => section.IncludedLines.Any(line => line.HasAmount) &&
                (onNeither.Contains(section.Id) ||
                    estimate.Conversions.Any(conversion => string.Equals(conversion.SectionId, section.Id, StringComparison.Ordinal)) ||
                    targets.Any(target => target.CanBeChosen && target.CanConvert(estimate, section))))
            .Select(section =>
            {
                var conversion = estimate.Conversions.FirstOrDefault(candidate => string.Equals(candidate.SectionId, section.Id, StringComparison.Ordinal));

                return new EstimateSectionConversionViewModel
                {
                    Section = section,
                    Conversion = conversion,
                    Record = conversion is { Status: EstimateConversionStatus.Done } && RecordRef.TryParse(conversion.TargetRef, out var record) && records.TryGetValue(record, out var summary) ? summary : null,
                    Targets = [.. targets.Where(target => target.CanBeChosen && target.CanConvert(estimate, section)).Select(target => target.Name)],
                    IsOrdered = conversion is { Status: EstimateConversionStatus.Done } && EstimateOrders.IsOrder(conversion.Target),
                    IsOnNeither = onNeither.Contains(section.Id),
                };
            })];
    }

    // The work roles, stages and conversion targets the lines editor offers, from the features that are on.
    private async Task<EstimateLinesEditorOptions> BuildQuoteOptionsAsync(Estimate estimate)
    {
        var services = HttpContext.RequestServices;
        var names = services.GetRequiredService<EstimateConversionTargetNames>();

        var options = new EstimateLinesEditorOptions
        {
            CanSeeCost = await _authorizationService.AuthorizeAsync(User, RatesPermissions.ViewCostRates),
            ConversionTargets = [.. services.GetServices<IEstimateConversionTarget>()
                .Where(target => target.CanBeChosen)
                .Select(target => new SelectListItem(names.NameOf(target.Name), target.Name))
                .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase)],
        };

        if (services.GetService<IWorkRoleManager>() is { } workRoles)
        {
            var used = estimate.Lines.Select(line => line.EstimateOptions?.WorkRoleId).Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);

            options.WorkRoles = [.. (await workRoles.GetAllAsync())
                .Where(role => role.Active || used.Contains(role.ItemId))
                .OrderBy(role => role.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(role => new SelectListItem(role.Name, role.ItemId))];
        }

        if (services.GetService<ITimeStageManager>() is { } stages)
        {
            var used = estimate.Lines.Select(line => line.EstimateOptions?.TimeStageId).Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);

            options.TimeStages = [.. (await stages.GetAllAsync())
                .Where(stage => stage.Enabled || used.Contains(stage.ItemId))
                .OrderBy(stage => stage.Position)
                .Select(stage => new SelectListItem(stage.Name, stage.ItemId))];
        }

        return options;
    }

    private async Task WarnNotADraftAsync(Estimate estimate)
        => await _notifier.WarningAsync(estimate.Status == EstimateStatus.PendingApproval
            ? H["This estimate is waiting for approval. It can be changed once it is decided."]
            : H["A sent estimate can't be changed. Revise it instead."]);

    private async Task<ApprovalRequest> FindPendingApprovalAsync(Estimate estimate)
        => estimate.Status == EstimateStatus.PendingApproval && HttpContext.RequestServices.GetService<IApprovalRequestManager>() is { } requests
            ? await requests.FindPendingAsync(InvoicingConstants.ApprovalTypes.Estimate, estimate.ItemId, cancellationToken: HttpContext.RequestAborted)
            : null;

    private async Task<IActionResult> CompleteAsync(EstimateCommandResult result, string itemId, LocalizedHtmlString success)
    {
        if (result.Estimate is null && result.Errors.Count == 0)
        {
            return NotFound();
        }

        if (result.Succeeded)
        {
            if (success is not null)
            {
                await _notifier.SuccessAsync(success);
            }
        }
        else
        {
            foreach (var error in result.Errors)
            {
                await _notifier.WarningAsync(new LocalizedHtmlString(error, HtmlEncoder.Default.Encode(error)));
            }
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    private async Task<Estimate> FindAsync(string itemId)
        => string.IsNullOrEmpty(itemId) ? null : await _estimates.FindByIdAsync(itemId);

    private async Task<InvoicingSettings> GetSettingsAsync()
        => await _siteService.GetSettingsAsync<InvoicingSettings>();

    private async Task<DateOnly> GetTodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

    private static void AddFilterRouteValues(EstimatesAdminIndexOptions options, RouteValueDictionary values)
    {
        if (!string.IsNullOrEmpty(options.Search))
        {
            values.TryAdd(_optionsSearch, options.Search);
        }

        if (options.Status.HasValue)
        {
            values.TryAdd(_optionsStatus, options.Status.Value);
        }
    }

    private List<SelectListItem> BuildStatusFilterItems(EstimateStatus? selected)
        =>
        [
            new(S["Any status"], string.Empty, selected is null),
            new(S["Draft"], nameof(EstimateStatus.Draft), selected == EstimateStatus.Draft),
            new(S["Waiting for approval"], nameof(EstimateStatus.PendingApproval), selected == EstimateStatus.PendingApproval),
            new(S["Awaiting answer"], nameof(EstimateStatus.Sent), selected == EstimateStatus.Sent),
            new(S["Accepted"], nameof(EstimateStatus.Accepted), selected == EstimateStatus.Accepted),
            new(S["Invoiced"], nameof(EstimateStatus.Invoiced), selected == EstimateStatus.Invoiced),
            new(S["Declined"], nameof(EstimateStatus.Declined), selected == EstimateStatus.Declined),
            new(S["Expired"], nameof(EstimateStatus.Expired), selected == EstimateStatus.Expired),
            new(S["Canceled"], nameof(EstimateStatus.Canceled), selected == EstimateStatus.Canceled),
        ];
}
