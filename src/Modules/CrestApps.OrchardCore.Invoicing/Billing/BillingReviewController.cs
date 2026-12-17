using System.Globalization;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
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
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Commerce &gt; Billing Review (plan M17): the queue of every source's billable work, filtered by customer, agreement,
/// project, period and source; approve, adjust with a reason, mark non-billable, defer, reopen and reverse, one item or
/// many; and posting the approved items to draft invoices.
/// </summary>
[Admin]
[Feature(InvoicingConstants.Features.Billing)]
public sealed class BillingReviewController : Controller
{
    private const string Open = "Open";
    private const string All = "All";
    private const int FilterRows = 2000;

    // The record kinds of agreements and projects, whose titles the record directory gives when their modules are on.
    private const string AgreementKind = CrestApps.OrchardCore.Agreements.AgreementsConstants.RecordKind;
    private const string ProjectKind = "Project";

    private readonly IBillingReviewService _review;
    private readonly IBillableItemManager _items;
    private readonly IRecordDirectory _records;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly ISession _session;
    private readonly INotifier _notifier;
    private readonly IBillingReviewAccessService _access;
    private readonly BillableItemSourceOptions _sources;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public BillingReviewController(
        IBillingReviewService review,
        IBillableItemManager items,
        IRecordDirectory records,
        IAuthorizationService authorizationService,
        ISiteService siteService,
        ILocalClock localClock,
        ISession session,
        INotifier notifier,
        IBillingReviewAccessService access,
        IOptions<BillableItemSourceOptions> sources,
        IStringLocalizerFactory localizerFactory,
        IHtmlLocalizer<BillingReviewController> htmlLocalizer,
        IStringLocalizer<BillingReviewController> stringLocalizer)
    {
        _review = review;
        _items = items;
        _records = records;
        _authorizationService = authorizationService;
        _siteService = siteService;
        _localClock = localClock;
        _session = session;
        _notifier = notifier;
        _access = access;
        _sources = sources.Value;
        _localizerFactory = localizerFactory;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    private BillingReviewer Reviewer
        => new(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, User.Identity?.Name);

    /// <summary>
    /// Lists the billable work to review.
    /// </summary>
    [Admin("commerce/billing-review", "BillingReviewIndex")]
    public async Task<IActionResult> Index(
        BillingReviewIndexOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return Forbid();
        }

        options ??= new BillingReviewIndexOptions();
        options.State = string.IsNullOrEmpty(options.State) ? Open : options.State;

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var query = QueryOf(options);
        query.AccountIds = scope.AccountIdsOrAll();
        var page = await _review.ListAsync(query, pager.Page, pager.PageSize, HttpContext.RequestAborted);
        var canPost = await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.PostBilling);
        var rows = await RowsAsync(page.Items, canPost);

        await BuildFiltersAsync(options, scope);
        options.BulkActions =
        [
            new SelectListItem(S["Approve"], BillableReviewActions.Approve),
            new SelectListItem(S["Mark non-billable"], BillableReviewActions.NonBillable),
            new SelectListItem(S["Defer"], BillableReviewActions.Defer),
            new SelectListItem(S["Reopen"], BillableReviewActions.Reopen),
        ];

        if (canPost)
        {
            options.BulkActions.Add(new SelectListItem(S["Post to invoices"], BillableReviewActions.Post));
            options.BulkActions.Add(new SelectListItem(S["Reverse"], BillableReviewActions.Reverse));
        }

        var routeData = new RouteData();
        AddRouteValues(options, routeData.Values);

        var filters = await shapeFactory.CreateAdminListFiltersAsync(
            "BillingReview",
            "billing-review-form",
            new AdminListFilter("Options.State", options.States, S["Filter by state"], S["State"]),
            new AdminListFilter("Options.Party", options.Parties, S["Filter by account"], S["Account"]),
            new AdminListFilter("Options.Agreement", options.Agreements, S["Filter by agreement"], S["Agreement"]),
            new AdminListFilter("Options.Project", options.Projects, S["Filter by project"], S["Project"]),
            new AdminListFilter("Options.Period", options.Periods, S["Filter by period"], S["Period"]),
            new AdminListFilter("Options.Source", options.Sources, S["Filter by source"], S["Source"]));

        return View(new BillingReviewIndexViewModel
        {
            Options = options,
            CanPost = canPost,
            Totals = [.. page.Items.GroupBy(item => item.Currency ?? string.Empty).Select(group => (group.Key, group.Sum(item => item.Amount), group.Count()))],
            List = new AdminListContext<BillingReviewRow>
            {
                Source = rows,
                ToolbarActions = filters,
                Pager = await shapeFactory.PagerAsync(pager, page.Count, routeData),
            },
        });
    }

    /// <summary>
    /// Keeps the search and filters in the address when the list's form is submitted.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("commerce/billing-review", "BillingReviewIndex")]
    public async Task<IActionResult> IndexFilterPost(BillingReviewIndexOptions options, PagerParameters pagerParameters)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is null)
        {
            return Forbid();
        }

        var values = new RouteValueDictionary();
        AddRouteValues(options ?? new BillingReviewIndexOptions(), values);

        if (pagerParameters.PageSize.HasValue)
        {
            values.TryAdd("pageSize", pagerParameters.PageSize.Value);
        }

        return RedirectToAction(nameof(Index), values);
    }

    /// <summary>
    /// Runs a bulk action on the chosen items.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.BulkAction")]
    [Admin("commerce/billing-review", "BillingReviewIndex")]
    public async Task<IActionResult> IndexBulkPost(BillingReviewIndexOptions options, IEnumerable<string> itemIds)
    {
        options ??= new BillingReviewIndexOptions();
        var ids = (itemIds ?? []).Where(id => !string.IsNullOrEmpty(id)).ToList();
        if (!await CanActAsync(options.BulkAction) || await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return Forbid();
        }

        // Only the items of the accounts the reviewer looks after are changed.
        ids = await InScopeAsync(scope, ids);

        if (ids.Count > 0)
        {
            await RunAsync(options.BulkAction, ids, options.Reason, null);
        }

        var values = new RouteValueDictionary();
        AddRouteValues(options, values);

        return RedirectToAction(nameof(Index), values);
    }

    /// <summary>
    /// Shows one item: what it is for, its history, and the form that adjusts, approves, defers or takes it off.
    /// </summary>
    [Admin("commerce/billing-review/item/{id}", "BillingReviewItem")]
    public async Task<IActionResult> Item(string id)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return Forbid();
        }

        if (await _items.FindByIdAsync(id, HttpContext.RequestAborted) is not { } item)
        {
            return NotFound();
        }

        if (!scope.Includes(item))
        {
            return Forbid();
        }

        return View(await ItemModelAsync(item, null));
    }

    /// <summary>
    /// Saves an adjustment of an item, with its reason.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Item))]
    [FormValueRequired("submit.Adjust")]
    [Admin("commerce/billing-review/item/{id}", "BillingReviewItem")]
    public async Task<IActionResult> ItemAdjustPost(string id, BillingReviewItemViewModel model)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return Forbid();
        }

        if (await _items.FindByIdAsync(id, HttpContext.RequestAborted) is not { } item)
        {
            return NotFound();
        }

        if (!scope.Includes(item))
        {
            return Forbid();
        }

        model ??= new BillingReviewItemViewModel();

        var change = new BillableItemChange
        {
            Quantity = model.Quantity is { } quantity && quantity != item.Quantity ? quantity : null,
            Description = string.Equals(model.Description?.Trim(), item.Description, StringComparison.Ordinal) ? null : model.Description,
            Reason = model.Reason,
        };

        if (model.UnitPrice is { } price && price != item.UnitPrice)
        {
            if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.AdjustBillableRates))
            {
                return Forbid();
            }

            change.UnitPrice = price;
        }

        if (change.Quantity is null && change.UnitPrice is null && change.Description is null)
        {
            ModelState.AddModelError(nameof(model.Quantity), S["Change the quantity, price or description to adjust the item."]);

            return View(nameof(Item), await ItemModelAsync(item, model));
        }

        var result = await _review.AdjustAsync(id, change, Reviewer, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(nameof(model.Reason), error);
            }

            return View(nameof(Item), await ItemModelAsync(await _items.FindByIdAsync(id, HttpContext.RequestAborted), model));
        }

        await _notifier.SuccessAsync(H["The item was adjusted. Its history keeps what it was before."]);

        return RedirectToAction(nameof(Item), new { id });
    }

    /// <summary>
    /// Approves, defers, takes off, reopens or reverses one item from its page or its row.
    /// </summary>
    [HttpPost]
    [Admin("commerce/billing-review/act/{id}/{act}", "BillingReviewAct")]
    public async Task<IActionResult> Act(string id, string act, string reason, DateOnly? deferUntil, string returnUrl, [FromForm(Name = "Options.Reason")] string listReason)
    {
        // From a row of the queue, the reason is the one typed in the queue's action bar.
        reason = string.IsNullOrWhiteSpace(reason) ? listReason : reason;

        if (!await CanActAsync(act) || await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return Forbid();
        }

        if ((await InScopeAsync(scope, [id])).Count == 0)
        {
            return Forbid();
        }

        await RunAsync(act, [id], reason, deferUntil);

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Item), new { id });
    }

    /// <summary>
    /// Shows the posting page: the cut-off day and what it posts.
    /// </summary>
    [Admin("commerce/billing-review/post", "BillingReviewPost")]
    public async Task<IActionResult> Post(DateOnly? cutOffDate)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.PostBilling))
        {
            return Forbid();
        }

        var settings = await _siteService.GetSettingsAsync<BillingReviewSettings>();
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        return View((await PreviewAsync(cutOffDate ?? today.AddDays(-Math.Max(0, settings.DefaultCutOffDays)))).Model);
    }

    /// <summary>
    /// Posts the approved items up to the cut-off day.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Post))]
    [Admin("commerce/billing-review/post", "BillingReviewPost")]
    public async Task<IActionResult> PostPost(BillingPostViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.PostBilling))
        {
            return Forbid();
        }

        model ??= new BillingPostViewModel();

        // Posting posts exactly what the page showed: a changed day or a changed set is shown again first.
        var (preview, itemIds) = await PreviewAsync(model.CutOffDate);

        if (model.PreviewedCutOffDate != model.CutOffDate)
        {
            ModelState.AddModelError(nameof(model.CutOffDate), S["The day changed. Check what is posted up to the new day, then post."]);

            return View(nameof(Post), preview);
        }

        if (!string.Equals(model.PreviewToken, preview.PreviewToken, StringComparison.Ordinal))
        {
            ModelState.AddModelError(nameof(model.CutOffDate), S["What is waiting to be posted changed since the page was shown. Check it again, then post."]);

            return View(nameof(Post), preview);
        }

        if (itemIds.Count == 0)
        {
            await _notifier.InformationAsync(H["Nothing approved was waiting to be posted up to that day."]);

            return RedirectToAction(nameof(Index));
        }

        var result = await _review.PostAsync(new BillingPostRequest { CutOffDate = model.CutOffDate, ItemIds = itemIds, Reviewer = Reviewer }, HttpContext.RequestAborted);

        await NotifyPostedAsync(result);

        return RedirectToAction(nameof(Index));
    }

    private async Task RunAsync(string action, IReadOnlyList<string> ids, string reason, DateOnly? deferUntil)
    {
        var token = HttpContext.RequestAborted;

        if (action == BillableReviewActions.Post)
        {
            // Chosen to post: approved by choosing them, and posted whatever their day.
            var waiting = new List<string>();

            foreach (var id in ids)
            {
                if (await _items.FindByIdAsync(id, token) is { EffectiveReviewState: BillableReviewState.Pending or BillableReviewState.Deferred })
                {
                    waiting.Add(id);
                }
            }

            if (waiting.Count > 0)
            {
                await _review.ApproveAsync(waiting, Reviewer, token);
            }

            await NotifyPostedAsync(await _review.PostAsync(new BillingPostRequest { CutOffDate = new DateOnly(9999, 12, 30), ItemIds = [.. ids], Reviewer = Reviewer }, token));

            return;
        }

        var result = action switch
        {
            BillableReviewActions.Approve => await _review.ApproveAsync(ids, Reviewer, token),
            BillableReviewActions.NonBillable => await _review.MarkNonBillableAsync(ids, reason, Reviewer, token),
            BillableReviewActions.Defer => await _review.DeferAsync(ids, deferUntil, reason, Reviewer, token),
            BillableReviewActions.Reopen => await _review.ReopenAsync(ids, Reviewer, token),
            BillableReviewActions.Reverse => await _review.ReverseAsync(ids, reason, Reviewer, token),
            _ => null,
        };

        if (result is null)
        {
            return;
        }

        if (result.Changed.Count > 0)
        {
            await _notifier.SuccessAsync(H.Plural(result.Changed.Count, "1 item was changed.", "{0} items were changed."));
        }

        foreach (var error in result.Errors)
        {
            await _notifier.WarningAsync(new LocalizedHtmlString(error, HtmlEncoder.Default.Encode(error)));
        }
    }

    private async Task NotifyPostedAsync(BillingPostResult result)
    {
        if (result.PostedItemIds.Count > 0)
        {
            await _notifier.SuccessAsync(H["{0} items were posted to {1} draft invoices.", result.PostedItemIds.Count, result.Invoices.Count]);
        }
        else if (result.Succeeded)
        {
            await _notifier.InformationAsync(H["Nothing approved was waiting to be posted up to that day."]);
        }

        if (result.SupersededItemIds.Count > 0)
        {
            await _notifier.InformationAsync(H["{0} items were taken off the bill because other items bill the same time.", result.SupersededItemIds.Count]);
        }

        foreach (var error in result.Errors)
        {
            await _notifier.WarningAsync(new LocalizedHtmlString(error, HtmlEncoder.Default.Encode(error)));
        }
    }

    // What posting up to a day posts: the approved items not on an invoice dated on or before it, and their fingerprint.
    private async Task<(BillingPostViewModel Model, IReadOnlyList<string> ItemIds)> PreviewAsync(DateOnly cutOffDate)
    {
        var approved = nameof(BillableReviewState.Approved);
        var last = cutOffDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var rows = (await _session.QueryIndex<BillableItemReviewIndex>(index => index.ReviewState == approved && !index.IsBilled && index.Date <= last, collection: InvoicingConstants.CollectionName)
            .OrderBy(index => index.Date)
            .ThenBy(index => index.Id)
            .Take(FilterRows)
            .ListAsync(HttpContext.RequestAborted)).ToList();
        var pending = nameof(BillableReviewState.Pending);
        var itemIds = rows.Select(row => row.ItemId).ToList();

        return (new BillingPostViewModel
        {
            CutOffDate = cutOffDate,
            PreviewedCutOffDate = cutOffDate,
            PreviewToken = PreviewTokenOf(cutOffDate, itemIds),
            Preview = [.. rows
                .GroupBy(row => (row.PartyName ?? row.PartyId, row.Currency))
                .OrderBy(group => group.Key.Item1, StringComparer.OrdinalIgnoreCase)
                .Select(group => (group.Key.Item1, group.Key.Currency, group.Count(), group.Sum(row => row.Amount)))],
            WaitingCount = await _session.QueryIndex<BillableItemReviewIndex>(index => index.ReviewState == pending, collection: InvoicingConstants.CollectionName).CountAsync(HttpContext.RequestAborted),
        }, itemIds);
    }

    /// <summary>
    /// Gets the fingerprint of what a posting shows: its day and its items, in any order.
    /// </summary>
    /// <param name="cutOffDate">The cut-off day.</param>
    /// <param name="itemIds">The items.</param>
    /// <returns>The fingerprint.</returns>
    internal static string PreviewTokenOf(DateOnly cutOffDate, IEnumerable<string> itemIds)
    {
        var text = cutOffDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" + string.Join(',', itemIds.Order(StringComparer.Ordinal));

        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }

    // Post and Reverse need Post Billing; the other actions are reviewing, which the scope decides.
    private async Task<bool> CanActAsync(string action)
        => action is not (BillableReviewActions.Post or BillableReviewActions.Reverse)
            || await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.PostBilling);

    private async Task<List<string>> InScopeAsync(AccountScope scope, IReadOnlyList<string> ids)
    {
        if (scope.All)
        {
            return [.. ids];
        }

        var inScope = new List<string>();

        foreach (var id in ids)
        {
            if (await _items.FindByIdAsync(id, HttpContext.RequestAborted) is { } item && scope.Includes(item))
            {
                inScope.Add(id);
            }
        }

        return inScope;
    }

    private async Task<BillingReviewItemViewModel> ItemModelAsync(BillableItem item, BillingReviewItemViewModel posted)
    {
        var canPost = await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.PostBilling);

        return new BillingReviewItemViewModel
        {
            Item = item,
            Row = (await RowsAsync([item], canPost))[0],
            CanAdjustRates = await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.AdjustBillableRates),
            CanPost = canPost,
            Quantity = posted?.Quantity ?? item.Quantity,
            UnitPrice = posted?.UnitPrice ?? item.UnitPrice,
            Description = posted?.Description ?? item.Description,
            Reason = posted?.Reason,
        };
    }

    private async Task<List<BillingReviewRow>> RowsAsync(IReadOnlyList<BillableItem> items, bool canPost)
    {
        var references = items
            .SelectMany(item => new[]
            {
                string.IsNullOrEmpty(item.AgreementId) ? default : new RecordRef(AgreementKind, item.AgreementId),
                string.IsNullOrEmpty(item.ProjectId) ? default : new RecordRef(ProjectKind, item.ProjectId),
                item.Subject,
            })
            .Where(reference => !reference.IsEmpty)
            .Distinct()
            .ToList();
        var summaries = references.Count == 0 ? new Dictionary<RecordRef, RecordSummary>() : await _records.GetSummariesAsync(references, HttpContext.RequestAborted);

        return [.. items.Select(item => new BillingReviewRow
        {
            Item = item,
            CanPost = canPost,
            AgreementTitle = TitleOf(summaries, AgreementKind, item.AgreementId),
            ProjectTitle = TitleOf(summaries, ProjectKind, item.ProjectId),
            SubjectTitle = item.Subject.IsEmpty ? null : summaries.GetValueOrDefault(item.Subject)?.Title ?? item.Subject.ToString(),
            SubjectUrl = item.Subject.IsEmpty ? null : summaries.GetValueOrDefault(item.Subject)?.AdminUrl,
        })];
    }

    private static string TitleOf(IReadOnlyDictionary<RecordRef, RecordSummary> summaries, string kind, string id)
        => string.IsNullOrEmpty(id) ? null : summaries.GetValueOrDefault(new RecordRef(kind, id))?.Title ?? id;

    private static BillingReviewQuery QueryOf(BillingReviewIndexOptions options)
    {
        var query = new BillingReviewQuery
        {
            Search = options.Search,
            Party = PartyRef.TryParse(options.Party, out var party) ? party : default,
            AgreementId = string.IsNullOrEmpty(options.Agreement) ? null : options.Agreement,
            ProjectId = string.IsNullOrEmpty(options.Project) ? null : options.Project,
            SourceType = string.IsNullOrEmpty(options.Source) ? null : options.Source,
            States = options.State switch
            {
                All => [],
                Open => [BillableReviewState.Pending, BillableReviewState.Approved],
                _ when Enum.TryParse<BillableReviewState>(options.State, out var state) => [state],
                _ => [BillableReviewState.Pending, BillableReviewState.Approved],
            },
        };

        if (DateOnly.TryParseExact(options.Period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
        {
            query.From = month;
            query.Through = month.AddMonths(1).AddDays(-1);
        }

        return query;
    }

    // The choices of the filters: the customers, agreements, projects and sources of the open items, and the last months.
    private async Task BuildFiltersAsync(BillingReviewIndexOptions options, AccountScope scope)
    {
        var open = new[] { nameof(BillableReviewState.Pending), nameof(BillableReviewState.Approved), nameof(BillableReviewState.Deferred) };
        var search = _session.QueryIndex<BillableItemReviewIndex>(index => index.ReviewState.IsIn(open), collection: InvoicingConstants.CollectionName);

        if (!scope.All)
        {
            var accounts = scope.AccountIds.ToArray();
            var account = PartyKinds.Account;
            search = search.Where(index => index.PartyKind == account && index.PartyId.IsIn(accounts));
        }

        var rows = (await search
            .OrderByDescending(index => index.Date)
            .Take(FilterRows)
            .ListAsync(HttpContext.RequestAborted)).ToList();

        options.States =
        [
            new SelectListItem(S["Open"], Open, options.State == Open),
            new SelectListItem(S["Waiting"], nameof(BillableReviewState.Pending), options.State == nameof(BillableReviewState.Pending)),
            new SelectListItem(S["Approved"], nameof(BillableReviewState.Approved), options.State == nameof(BillableReviewState.Approved)),
            new SelectListItem(S["Deferred"], nameof(BillableReviewState.Deferred), options.State == nameof(BillableReviewState.Deferred)),
            new SelectListItem(S["Non-billable"], nameof(BillableReviewState.NonBillable), options.State == nameof(BillableReviewState.NonBillable)),
            new SelectListItem(S["Posted"], nameof(BillableReviewState.Posted), options.State == nameof(BillableReviewState.Posted)),
            new SelectListItem(S["All"], All, options.State == All),
        ];

        options.Parties = [new SelectListItem(S["Any account"], string.Empty, string.IsNullOrEmpty(options.Party))];
        options.Parties.AddRange(rows
            .Where(row => !string.IsNullOrEmpty(row.PartyId))
            .GroupBy(row => row.PartyKind + ":" + row.PartyId, StringComparer.Ordinal)
            .Select(group => new SelectListItem(group.First().PartyName ?? group.First().PartyId, group.Key, group.Key == options.Party))
            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase));

        var agreements = rows.Where(row => !string.IsNullOrEmpty(row.AgreementId)).Select(row => row.AgreementId).Distinct(StringComparer.Ordinal).ToList();
        var projects = rows.Where(row => !string.IsNullOrEmpty(row.ProjectId)).Select(row => row.ProjectId).Distinct(StringComparer.Ordinal).ToList();
        var titles = await _records.GetSummariesAsync([.. agreements.Select(id => new RecordRef(AgreementKind, id)), .. projects.Select(id => new RecordRef(ProjectKind, id))], HttpContext.RequestAborted);

        options.Agreements = [new SelectListItem(S["Any agreement"], string.Empty, string.IsNullOrEmpty(options.Agreement))];
        options.Agreements.AddRange(agreements
            .Select(id => new SelectListItem(TitleOf(titles, AgreementKind, id), id, id == options.Agreement))
            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase));

        options.Projects = [new SelectListItem(S["Any project"], string.Empty, string.IsNullOrEmpty(options.Project))];
        options.Projects.AddRange(projects
            .Select(id => new SelectListItem(TitleOf(titles, ProjectKind, id), id, id == options.Project))
            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase));

        options.Sources = [new SelectListItem(S["Any source"], string.Empty, string.IsNullOrEmpty(options.Source))];
        options.Sources.AddRange(rows
            .Select(row => row.SourceType ?? BillingReviewQuery.ManualSource)
            .Append(options.Source)
            .Where(source => !string.IsNullOrEmpty(source))
            .Distinct(StringComparer.Ordinal)
            .Select(source => new SelectListItem(SourceName(source), source, source == options.Source))
            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase));

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        options.Periods = [new SelectListItem(S["Any period"], string.Empty, string.IsNullOrEmpty(options.Period))];

        for (var back = 0; back < 12; back++)
        {
            var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-back);
            var value = month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

            options.Periods.Add(new SelectListItem(month.ToString("Y", CultureInfo.CurrentCulture), value, value == options.Period));
        }
    }

    // The name of a source its module registered (AddBillableItemSource); a source of a module now off shows its type.
    private string SourceName(string source)
        => _sources.Sources.TryGetValue(source, out var registered) ? _localizerFactory.Localize(registered.DisplayName).Value : source;

    private static void AddRouteValues(BillingReviewIndexOptions options, RouteValueDictionary values)
    {
        void Add(string name, string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                values.TryAdd("Options." + name, value);
            }
        }

        Add(nameof(options.Search), options.Search);
        Add(nameof(options.State), options.State);
        Add(nameof(options.Party), options.Party);
        Add(nameof(options.Agreement), options.Agreement);
        Add(nameof(options.Project), options.Project);
        Add(nameof(options.Period), options.Period);
        Add(nameof(options.Source), options.Source);
    }
}
