using System.Globalization;
using System.Security.Claims;
using System.Text;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Expenses.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Records;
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
using CrestApps.OrchardCore.Tabular;

namespace CrestApps.OrchardCore.Expenses.Controllers;

/// <summary>
/// My Work &gt; Expenses (a person's own reports) and Content &gt; Expenses (everyone's, for those who approve and
/// reimburse), and the page of one report: its expenses with receipts, and submitting, approving or rejecting it.
/// </summary>
[Admin]
public sealed class ExpenseReportsController : Controller
{
    private readonly IExpenseReportService _reports;
    private readonly ExpenseReportStore _store;
    private readonly ExpenseCategoryStore _categories;
    private readonly IExpenseAccessService _access;
    private readonly IAttachmentService _attachments;
    private readonly IRecordDirectory _records;
    private readonly ExpenseReferenceAccess _references;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly ILocalClock _localClock;
    private readonly IProductCurrencyProvider _currencies;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseReportsController"/> class.
    /// </summary>
    public ExpenseReportsController(
        IExpenseReportService reports,
        ExpenseReportStore store,
        ExpenseCategoryStore categories,
        IExpenseAccessService access,
        IAttachmentService attachments,
        IRecordDirectory records,
        ExpenseReferenceAccess references,
        IAuthorizationService authorizationService,
        INotifier notifier,
        ILocalClock localClock,
        IEnumerable<IProductCurrencyProvider> currencies,
        IHtmlLocalizer<ExpenseReportsController> htmlLocalizer,
        IStringLocalizer<ExpenseReportsController> stringLocalizer)
    {
        _reports = reports;
        _store = store;
        _categories = categories;
        _access = access;
        _attachments = attachments;
        _records = records;
        _references = references;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _localClock = localClock;

        // Registered only when Products is on.
        _currencies = currencies.LastOrDefault();
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// The bulk action that marks the chosen approved reports reimbursed.
    /// </summary>
    internal const string MarkReimbursedAction = "MarkReimbursed";

    // Without Accounts the expense form leaves its customer picker out, without Agreements its agreement picker.
    private const string AgreementKind = global::CrestApps.OrchardCore.Agreements.AgreementsConstants.RecordKind;
    private const string AccountKind = "Account";
    private const string ProjectKind = global::CrestApps.OrchardCore.Projects.ProjectsConstants.RecordKinds.Project;

    private string UserId
        => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>
    /// Lists the signed-in person's own expense reports.
    /// </summary>
    [Admin("my-work/expenses", "MyExpenses")]
    public Task<IActionResult> Mine(ExpenseReportListOptions options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
        => ListAsync(true, options, pagerParameters, pagerOptions.Value, shapeFactory);

    /// <summary>
    /// Keeps the filters in the address when the list's form is submitted.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Mine))]
    [FormValueRequired("submit.Filter")]
    [Admin("my-work/expenses", "MyExpenses")]
    public IActionResult MineFilterPost(ExpenseReportListOptions options)
        => RedirectToAction(nameof(Mine), RouteOf(options));

    /// <summary>
    /// Lists everyone's expense reports.
    /// </summary>
    [Admin("expenses/reports", "ExpenseReportsIndex")]
    public async Task<IActionResult> Index(ExpenseReportListOptions options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ExpensesPermissions.ViewAllExpenses))
        {
            return Forbid();
        }

        return await ListAsync(false, options, pagerParameters, pagerOptions.Value, shapeFactory);
    }

    /// <summary>
    /// Keeps the filters in the address when the list's form is submitted.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("expenses/reports", "ExpenseReportsIndex")]
    public IActionResult IndexFilterPost(ExpenseReportListOptions options)
        => RedirectToAction(nameof(Index), RouteOf(options));

    /// <summary>
    /// Marks the chosen approved reports reimbursed.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.BulkAction")]
    [Admin("expenses/reports", "ExpenseReportsIndex")]
    public async Task<IActionResult> IndexBulkPost(ExpenseReportListOptions options, IEnumerable<string> itemIds, string reference)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ExpensesPermissions.ApproveExpenses))
        {
            return Forbid();
        }

        var ids = (itemIds ?? []).Where(id => !string.IsNullOrEmpty(id)).ToList();

        if (ids.Count > 0 && string.Equals(options?.BulkAction, MarkReimbursedAction, StringComparison.Ordinal))
        {
            var marked = await _reports.MarkReimbursedAsync(ids, string.IsNullOrWhiteSpace(reference) ? S["Marked by {0}", User.Identity?.Name] : reference, HttpContext.RequestAborted);

            await _notifier.SuccessAsync(H["{0} of {1} reports were marked reimbursed. Only approved reports can be.", marked.Count, ids.Count]);
        }

        return RedirectToAction(nameof(Index), RouteOf(options));
    }

    /// <summary>
    /// Downloads the approved reports that still owe their people money, for a bank or accounting import: one row per
    /// report with the person, the day it was approved and the amount paid personally. The reports stay approved until
    /// they are marked reimbursed, so the export can be taken again.
    /// </summary>
    [Admin("expenses/reports/reimbursements.csv", "ExpenseReimbursementExport")]
    public async Task<IActionResult> ReimbursementExport()
    {
        if (!await _authorizationService.AuthorizeAsync(User, ExpensesPermissions.ApproveExpenses))
        {
            return Forbid();
        }

        var builder = new StringBuilder();

        CsvWriter.AppendRow(builder, S["Report"], S["Title"], S["Person"], S["User ID"], S["Approved"], S["Currency"], S["Amount"]);

        foreach (var report in (await _store.ListByStatusAsync(ExpenseReportStatus.Approved, HttpContext.RequestAborted)).Where(report => report.Reimbursable > 0m).OrderBy(report => report.Number, StringComparer.Ordinal))
        {
            var approved = report.DecidedUtc is { } decided
                ? DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(decided, DateTimeKind.Utc))).DateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : null;

            CsvWriter.AppendRow(builder, report.Number, report.Title, report.UserName, report.UserId, approved, report.Currency, CurrencyScale.Format(report.Reimbursable, report.Currency));
        }

        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(builder.ToString())).ToArray(), "text/csv", "expense-reimbursements.csv");
    }

    /// <summary>
    /// Shows the form that starts a new expense report for the signed-in person. Nothing is kept, and no number is
    /// taken, until the form is saved.
    /// </summary>
    [Admin("my-work/expenses/create", "MyExpensesCreate")]
    public async Task<IActionResult> Create()
    {
        if (!await _authorizationService.AuthorizeAsync(User, ExpensesPermissions.SubmitExpenses) || string.IsNullOrEmpty(UserId))
        {
            return Forbid();
        }

        var today = (await _localClock.GetLocalNowAsync()).DateTime;

        return View(new NewExpenseReportViewModel { Title = S["Expenses for {0}", today.ToString("Y", CultureInfo.CurrentCulture)] });
    }

    /// <summary>
    /// Starts a new expense report for the signed-in person.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("my-work/expenses/create", "MyExpensesCreate")]
    public async Task<IActionResult> CreatePost(NewExpenseReportViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ExpensesPermissions.SubmitExpenses) || string.IsNullOrEmpty(UserId))
        {
            return Forbid();
        }

        model ??= new NewExpenseReportViewModel();

        if (string.IsNullOrWhiteSpace(model.Title))
        {
            ModelState.AddModelError(nameof(model.Title), S["Give the report a title."]);

            return View(model);
        }

        var result = await _reports.CreateAsync(UserId, User.Identity?.Name, model.Title, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return View(model);
        }

        return RedirectToAction(nameof(Report), new { id = result.Report.ItemId });
    }

    /// <summary>
    /// Shows an expense report.
    /// </summary>
    /// <param name="id">The report's id.</param>
    /// <param name="itemId">The expense to change, when one of a report that can still be changed is opened in the editor.</param>
    [Admin("expenses/report/{id}", "ExpenseReportDisplay")]
    public async Task<IActionResult> Report(string id, string itemId = null)
    {
        if (await _reports.FindAsync(id, HttpContext.RequestAborted) is not { } report)
        {
            return NotFound();
        }

        if (!await _access.CanViewAsync(User, report, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        var editing = !string.IsNullOrEmpty(itemId) && await _access.CanEditAsync(User, report, HttpContext.RequestAborted)
            ? report.Items.FirstOrDefault(item => string.Equals(item.Id, itemId, StringComparison.Ordinal))
            : null;

        return View(await ReportModelAsync(report, editing is null ? await AIReceiptAsync(report) : EditorOf(editing)));
    }

    // A saved expense opened in the editor: every field the person can change, the reason for a policy exception included.
    internal static ExpenseItemEditorViewModel EditorOf(ExpenseItem item)
        => new()
        {
            Id = item.Id,
            Date = item.Date,
            CategoryId = item.CategoryId,
            Description = item.Description,
            Merchant = item.Merchant,
            Quantity = item.Quantity,
            Amount = item.Amount,
            Currency = item.Currency,
            PaymentMethod = item.PaymentMethod,
            AccountId = item.AccountId,
            AgreementId = item.AgreementId,
            ProjectId = item.ProjectId,
            Billable = item.Billable,
            Justification = item.Justification,
        };

    // An accepted AI receipt suggestion fills the expense editor; the person picks the category and saves it.
    private async Task<ExpenseItemEditorViewModel> AIReceiptAsync(ExpenseReport report)
    {
        if (!Request.Query.TryGetValue("aiReceipt", out var suggestionId)
            || HttpContext.RequestServices.GetService<global::CrestApps.OrchardCore.AI.Suggestions.Services.IAISuggestionService>() is not { } suggestions
            || await suggestions.FindAsync(suggestionId.ToString(), HttpContext.RequestAborted) is not { } suggestion
            || suggestion.Kind != global::CrestApps.OrchardCore.Expenses.AI.Suggestions.ReceiptExtractionKind.KindName
            || suggestion.Subject.Id != report.ItemId
            || suggestion.Status != global::CrestApps.OrchardCore.AI.Suggestions.Models.AISuggestionStatus.Accepted
            || suggestion.DecidedByUserId != UserId
            || global::CrestApps.OrchardCore.Expenses.AI.Suggestions.ReceiptExtractionKind.Fields(suggestion) is not { } fields)
        {
            return null;
        }

        return new ExpenseItemEditorViewModel
        {
            Date = fields.Date ?? DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime),
            Merchant = fields.Merchant,
            Description = fields.Merchant,
            Amount = fields.Amount,
            Currency = fields.Currency ?? report.Currency,
        };
    }

    /// <summary>
    /// Adds an expense to a report, or changes one, with its receipt.
    /// </summary>
    /// <param name="id">The report's id.</param>
    /// <param name="item">The expense.</param>
    [HttpPost]
    [Admin("expenses/report/{id}/item", "ExpenseReportSaveItem")]
    public async Task<IActionResult> SaveItem(string id, [Bind(Prefix = "NewItem")] ExpenseItemEditorViewModel item)
    {
        if (await _reports.FindAsync(id, HttpContext.RequestAborted) is not { } report)
        {
            return NotFound();
        }

        if (!await _access.CanEditAsync(User, report, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        item ??= new ExpenseItemEditorViewModel();

        // Before the receipt is stored: a refused expense leaves nothing behind.
        if (!await CheckReferencesAsync(report, item))
        {
            return View(nameof(Report), await ReportModelAsync(report, item));
        }

        string receiptId = null;

        if (item.Receipt is { Length: > 0 } file)
        {
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, HttpContext.RequestAborted);

            var stored = await _attachments.AddAsync(
            [
                new AttachmentUpload
                {
                    Owner = new RecordRef(ExpensesConstants.RecordKinds.ExpenseReport, report.ItemId),
                    FileName = file.FileName,
                    DeclaredContentType = file.ContentType,
                    Content = buffer.ToArray(),
                    UploadedBy = new PartyRef(PartyKinds.User, UserId),
                },
            ], HttpContext.RequestAborted);

            if (!stored.Succeeded)
            {
                foreach (var error in stored.Errors)
                {
                    ModelState.AddModelError("NewItem.Receipt", error);
                }

                return View(nameof(Report), await ReportModelAsync(report, item));
            }

            receiptId = stored.Attachments[0].ItemId;
        }

        var result = await _reports.SaveItemAsync(id, new ExpenseItem
        {
            Id = string.IsNullOrEmpty(item.Id) ? null : item.Id,
            Date = item.Date,
            CategoryId = item.CategoryId,
            Description = item.Description,
            Merchant = item.Merchant,
            Quantity = item.Quantity,
            Amount = item.Amount,
            Currency = item.Currency,
            PaymentMethod = item.PaymentMethod,
            AccountId = Blank(item.AccountId),
            AgreementId = Blank(item.AgreementId),
            ProjectId = Blank(item.ProjectId),
            Subject = !string.IsNullOrWhiteSpace(item.ProjectId) ? new RecordRef("Project", item.ProjectId) : default,
            Billable = item.Billable,
            Justification = item.Justification,
            ReceiptAttachmentId = receiptId,
        }, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            if (receiptId is not null)
            {
                await _attachments.DeleteAsync(receiptId, HttpContext.RequestAborted);
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return View(nameof(Report), await ReportModelAsync(report, item));
        }

        var saved = result.Report.Items.LastOrDefault(existing => existing.Id == item.Id) ?? result.Report.Items[^1];

        if (!string.IsNullOrEmpty(saved.PossibleDuplicateOf))
        {
            await _notifier.WarningAsync(H["This expense looks like one already entered on the same day for the same amount. Check it isn't claimed twice."]);
        }

        if (saved.PolicyFlags.Count > 0 && string.IsNullOrEmpty(saved.Justification))
        {
            await _notifier.WarningAsync(H["This expense is outside policy. Explain why before you submit the report."]);
        }

        return RedirectToAction(nameof(Report), new { id });
    }

    /// <summary>
    /// Removes an expense from a report.
    /// </summary>
    /// <param name="id">The report's id.</param>
    /// <param name="itemId">The expense's id.</param>
    [HttpPost]
    [Admin("expenses/report/{id}/remove/{itemId}", "ExpenseReportRemoveItem")]
    public async Task<IActionResult> RemoveItem(string id, string itemId)
    {
        if (await _reports.FindAsync(id, HttpContext.RequestAborted) is not { } report)
        {
            return NotFound();
        }

        if (!await _access.CanEditAsync(User, report, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        await NotifyAsync(await _reports.RemoveItemAsync(id, itemId, HttpContext.RequestAborted), H["The expense has been removed."]);

        return RedirectToAction(nameof(Report), new { id });
    }

    /// <summary>
    /// Submits a report for approval.
    /// </summary>
    /// <param name="id">The report's id.</param>
    [HttpPost]
    [Admin("expenses/report/{id}/submit", "ExpenseReportSubmit")]
    public async Task<IActionResult> Submit(string id)
    {
        if (await _reports.FindAsync(id, HttpContext.RequestAborted) is not { } report)
        {
            return NotFound();
        }

        if (!await _access.CanEditAsync(User, report, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        await NotifyAsync(await _reports.SubmitAsync(id, User, HttpContext.RequestAborted), H["The report has been submitted for approval."]);

        return RedirectToAction(nameof(Report), new { id });
    }

    /// <summary>
    /// Approves a submitted report, rejecting the expenses chosen.
    /// </summary>
    /// <param name="id">The report's id.</param>
    /// <param name="rejectedItemIds">The expenses to reject.</param>
    [HttpPost]
    [Admin("expenses/report/{id}/approve", "ExpenseReportApprove")]
    public async Task<IActionResult> Approve(string id, string[] rejectedItemIds)
    {
        if (await _reports.FindAsync(id, HttpContext.RequestAborted) is not { } report)
        {
            return NotFound();
        }

        if (!await CanDecideAsync(report))
        {
            return Forbid();
        }

        // A report waiting in Approvals is decided there, stage by stage: deciding it here would skip the stages left.
        if (await FindPendingApprovalAsync(report) is not null)
        {
            await _notifier.WarningAsync(H["The report is waiting in Approvals. Decide it on its approval request."]);

            return RedirectToAction(nameof(Report), new { id });
        }

        await NotifyAsync(await _reports.ApproveAsync(id, User.Identity?.Name, rejectedItemIds, HttpContext.RequestAborted), H["The report has been approved."]);

        return RedirectToAction(nameof(Report), new { id });
    }

    /// <summary>
    /// Rejects a submitted report.
    /// </summary>
    /// <param name="id">The report's id.</param>
    /// <param name="reason">Why.</param>
    [HttpPost]
    [Admin("expenses/report/{id}/reject", "ExpenseReportReject")]
    public async Task<IActionResult> Reject(string id, string reason)
    {
        if (await _reports.FindAsync(id, HttpContext.RequestAborted) is not { } report)
        {
            return NotFound();
        }

        if (!await CanDecideAsync(report))
        {
            return Forbid();
        }

        // A report waiting in Approvals is decided there, stage by stage: deciding it here would skip the stages left.
        if (await FindPendingApprovalAsync(report) is not null)
        {
            await _notifier.WarningAsync(H["The report is waiting in Approvals. Decide it on its approval request."]);

            return RedirectToAction(nameof(Report), new { id });
        }

        await NotifyAsync(await _reports.RejectAsync(id, User.Identity?.Name, reason, HttpContext.RequestAborted), H["The report has been rejected. Its person can change and submit it again."]);

        return RedirectToAction(nameof(Report), new { id });
    }

    /// <summary>
    /// Deletes a draft report of the signed-in person, with its receipts.
    /// </summary>
    /// <param name="id">The report's id.</param>
    /// <param name="manager">The report manager.</param>
    [HttpPost]
    [Admin("expenses/report/{id}/delete", "ExpenseReportDelete")]
    public async Task<IActionResult> Delete(string id, [FromServices] CrestApps.Core.Services.ICatalogManager<ExpenseReport> manager)
    {
        if (await _reports.FindAsync(id, HttpContext.RequestAborted) is not { } report)
        {
            return NotFound();
        }

        if (report.Status != ExpenseReportStatus.Draft || !await _access.CanEditAsync(User, report, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        foreach (var attachment in await _attachments.ListAsync(new RecordRef(ExpensesConstants.RecordKinds.ExpenseReport, report.ItemId), HttpContext.RequestAborted))
        {
            await _attachments.DeleteAsync(attachment.ItemId, HttpContext.RequestAborted);
        }

        await manager.DeleteAsync(report, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The report has been deleted."]);

        return RedirectToAction(nameof(Mine));
    }

    // An expense is charged only to records the person may view. What the expense already holds is kept: someone else may
    // have charged it, or the person viewed it then. A refused id leaves the form, so no picker names its record.
    private async Task<bool> CheckReferencesAsync(ExpenseReport report, ExpenseItemEditorViewModel item)
    {
        var saved = string.IsNullOrEmpty(item.Id) ? null : report.Items.FirstOrDefault(existing => string.Equals(existing.Id, item.Id, StringComparison.Ordinal));
        var succeeded = true;

        item.AccountId = Blank(item.AccountId);
        item.AgreementId = Blank(item.AgreementId);
        item.ProjectId = Blank(item.ProjectId);

        if (IsNew(item.AccountId, saved?.AccountId) && !await _references.CanViewAccountAsync(User, item.AccountId))
        {
            item.AccountId = Refuse(nameof(item.AccountId), saved?.AccountId, S["Choose a customer you can view."]);
        }

        if (IsNew(item.AgreementId, saved?.AgreementId) && !await _references.CanViewRecordAsync(User, AgreementKind, item.AgreementId, HttpContext.RequestAborted))
        {
            item.AgreementId = Refuse(nameof(item.AgreementId), saved?.AgreementId, S["Choose an agreement you can view."]);
        }

        if (IsNew(item.ProjectId, saved?.ProjectId) && !await _references.CanViewRecordAsync(User, ProjectKind, item.ProjectId, HttpContext.RequestAborted))
        {
            item.ProjectId = Refuse(nameof(item.ProjectId), saved?.ProjectId, S["Choose a project you can view."]);
        }

        return succeeded;

        static bool IsNew(string posted, string kept)
            => posted is not null && !string.Equals(posted, kept, StringComparison.Ordinal);

        string Refuse(string field, string kept, string error)
        {
            var key = $"NewItem.{field}";

            succeeded = false;
            ModelState.SetModelValue(key, kept, kept);
            ModelState.AddModelError(key, error);

            return kept;
        }
    }

    // The report's request still pending in Approvals, when Approvals is on and the report is submitted.
    private async Task<ApprovalRequest> FindPendingApprovalAsync(ExpenseReport report)
        => report.Status == ExpenseReportStatus.Submitted
            && HttpContext.RequestServices.GetService<IApprovalRequestManager>() is { } requests
            ? await requests.FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, report.ItemId, cancellationToken: HttpContext.RequestAborted)
            : null;

    // Approving takes Approve expenses, never one's own report, and the policy exception permission when an expense
    // is outside policy.
    private async Task<bool> CanDecideAsync(ExpenseReport report)
        => !string.Equals(report.UserId, UserId, StringComparison.Ordinal)
            && await _authorizationService.AuthorizeAsync(User, ExpensesPermissions.ApproveExpenses)
            && (!report.HasPolicyExceptions || await _authorizationService.AuthorizeAsync(User, ExpensesPermissions.ApproveExpensePolicyExceptions));

    private async Task<IActionResult> ListAsync(bool mine, ExpenseReportListOptions options, PagerParameters pagerParameters, PagerOptions pagerOptions, IShapeFactory shapeFactory)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return Forbid();
        }

        options ??= new ExpenseReportListOptions();

        var pager = new Pager(pagerParameters, pagerOptions);
        var effective = mine ? new ExpenseScope(false, UserId) : scope;
        var (reports, count) = await _store.ListAsync(effective, new ExpenseReportQuery
        {
            Search = options.Search,
            Status = options.Status,
            PolicyExceptionsOnly = options.PolicyExceptionsOnly,
            Skip = pager.GetStartIndex(),
            Take = pager.PageSize,
        }, HttpContext.RequestAborted);

        options.Statuses =
        [
            new SelectListItem(S["Any status"], string.Empty, options.Status is null),
            .. Enum.GetValues<ExpenseReportStatus>().Select(status => new SelectListItem(StatusName(status), status.ToString(), options.Status == status)),
        ];

        var routeData = new RouteData();

        foreach (var value in RouteOf(options))
        {
            routeData.Values[value.Key] = value.Value;
        }

        var exceptions = new List<SelectListItem>
        {
            new(S["Every report"], "false", !options.PolicyExceptionsOnly),
            new(S["Outside policy"], "true", options.PolicyExceptionsOnly),
        };

        var filters = await shapeFactory.CreateAdminListFiltersAsync(
            "ExpenseReports",
            "expense-reports-form",
            new AdminListFilter("Options.Status", options.Statuses, S["Filter by status"], S["Status"]),
            new AdminListFilter("Options.PolicyExceptionsOnly", exceptions, S["Filter by policy"], S["Policy"]));

        var canApprove = !mine && await _authorizationService.AuthorizeAsync(User, ExpensesPermissions.ApproveExpenses);

        if (canApprove)
        {
            options.BulkActions = [new SelectListItem(S["Mark reimbursed"], MarkReimbursedAction)];
        }

        return View(mine ? nameof(Mine) : nameof(Index), new ExpenseReportListViewModel
        {
            Mine = mine,
            Options = options,
            CanApprove = canApprove,
            CanExport = canApprove,
            List = new AdminListContext<ExpenseReport>
            {
                Source = reports,
                ToolbarActions = filters,
                Pager = await shapeFactory.PagerAsync(pager, count, routeData),
            },
        });
    }

    private async Task<ExpenseReportViewModel> ReportModelAsync(ExpenseReport report, ExpenseItemEditorViewModel newItem)
    {
        var categories = await _categories.ListEnabledAsync(HttpContext.RequestAborted);
        var categoryById = (await _categories.GetAllAsync(HttpContext.RequestAborted)).ToDictionary(category => category.ItemId, StringComparer.Ordinal);
        var receiptIds = report.Items.Select(item => item.ReceiptAttachmentId).Where(id => !string.IsNullOrEmpty(id)).ToArray();
        var receipts = receiptIds.Length == 0 ? [] : await _attachments.GetAsync(receiptIds, HttpContext.RequestAborted);

        var refs = report.Items
            .SelectMany(item => new[]
            {
                string.IsNullOrEmpty(item.AccountId) ? default : new RecordRef("Account", item.AccountId),
                string.IsNullOrEmpty(item.AgreementId) ? default : new RecordRef("Agreement", item.AgreementId),
                string.IsNullOrEmpty(item.ProjectId) ? default : new RecordRef("Project", item.ProjectId),
            })
            .Where(record => !record.IsEmpty)
            .Distinct()
            .ToList();
        var summaries = refs.Count == 0 ? new Dictionary<RecordRef, RecordSummary>() : await _records.GetSummariesAsync(refs, HttpContext.RequestAborted);
        var subjectTitles = summaries.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value.Title, StringComparer.Ordinal);

        // Accounts are content items: their names come from the content items when no record source names them.
        var accountIds = report.Items.Select(item => item.AccountId)
            .Append(newItem?.AccountId)
            .Where(id => !string.IsNullOrEmpty(id) && !subjectTitles.ContainsKey(new RecordRef(AccountKind, id).ToString()))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        foreach (var (accountId, name) in await _references.GetAccountNamesAsync(accountIds))
        {
            subjectTitles[new RecordRef(AccountKind, accountId).ToString()] = name;
        }

        newItem ??= new ExpenseItemEditorViewModel
        {
            Date = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime),
            Currency = report.Currency,
        };

        // A report waiting in Approvals is decided there, stage by stage, not on its page.
        string approvalUrl = null;

        if (await FindPendingApprovalAsync(report) is { } pending)
        {
            approvalUrl = Url.Action("Decide", "ApprovalRequests", new { area = "CrestApps.OrchardCore.Approvals", id = pending.ItemId });
        }

        return new ExpenseReportViewModel
        {
            Report = report,
            ApprovalUrl = approvalUrl,
            Mine = string.Equals(report.UserId, UserId, StringComparison.Ordinal),
            CanEdit = await _access.CanEditAsync(User, report, HttpContext.RequestAborted),
            CanApprove = approvalUrl is null && report.Status == ExpenseReportStatus.Submitted && await CanDecideAsync(report),
            CanApproveExceptions = await _authorizationService.AuthorizeAsync(User, ExpensesPermissions.ApproveExpensePolicyExceptions),
            NewItem = newItem,
            Categories = [.. categories.Select(category => new SelectListItem(category.Name, category.ItemId, category.ItemId == newItem.CategoryId))],
            CategoryById = categoryById,
            ReceiptNames = receipts.ToDictionary(attachment => attachment.ItemId, attachment => attachment.FileName, StringComparer.Ordinal),
            SubjectTitles = subjectTitles,
            AccountSearchUrl = Url.RouteUrl(AccountsConstants.RouteNames.Search),
            CanPickAgreements = _records.GetSource(AgreementKind) is not null,
            Currencies = await _currencies.GetSelectListAsync(newItem.Currency, HttpContext.RequestAborted),
        };
    }

    private async Task NotifyAsync(ExpenseResult result, LocalizedHtmlString success)
    {
        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(success);

            return;
        }

        foreach (var error in result.Errors)
        {
            await _notifier.ErrorAsync(H["{0}", error]);
        }
    }

    private string StatusName(ExpenseReportStatus status)
        => status switch
        {
            ExpenseReportStatus.Draft => S["Draft"],
            ExpenseReportStatus.Submitted => S["Submitted"],
            ExpenseReportStatus.Approved => S["Approved"],
            ExpenseReportStatus.Rejected => S["Rejected"],
            _ => S["Reimbursed"],
        };

    private static RouteValueDictionary RouteOf(ExpenseReportListOptions options)
    {
        var values = new RouteValueDictionary();

        if (options is null)
        {
            return values;
        }

        if (!string.IsNullOrWhiteSpace(options.Search))
        {
            values["Options.Search"] = options.Search.Trim();
        }

        if (options.Status is { } status)
        {
            values["Options.Status"] = status.ToString();
        }

        if (options.PolicyExceptionsOnly)
        {
            values["Options.PolicyExceptionsOnly"] = "true";
        }

        return values;
    }

    private static string Blank(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
