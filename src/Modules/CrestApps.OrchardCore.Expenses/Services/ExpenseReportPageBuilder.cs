using System.Security.Claims;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.ViewModels;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// Gathers what an expense report's page shows: the report, the names of what its expenses are charged to, its receipts
/// and the choices of the expense form.
/// </summary>
public sealed class ExpenseReportPageBuilder
{
    private const string AccountKind = "Account";
    private const string AgreementKind = "Agreement";

    private readonly ExpenseCategoryStore _categories;
    private readonly IExpenseAccessService _access;
    private readonly IAttachmentService _attachments;
    private readonly IRecordDirectory _records;
    private readonly ExpenseReferenceAccess _references;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;
    private readonly IProductCurrencyProvider _currencies;

    public ExpenseReportPageBuilder(
        ExpenseCategoryStore categories,
        IExpenseAccessService access,
        IAttachmentService attachments,
        IRecordDirectory records,
        ExpenseReferenceAccess references,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        IProductCurrencyProvider currencies = null)
    {
        _categories = categories;
        _access = access;
        _attachments = attachments;
        _records = records;
        _references = references;
        _authorizationService = authorizationService;
        _localClock = localClock;

        // Registered only when Products is on.
        _currencies = currencies;
    }

    /// <summary>
    /// Builds the page of a report the viewer may see.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="newItem">The expense being entered, or <see langword="null"/> for an empty form.</param>
    /// <param name="user">The viewer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<ExpenseReportViewModel> BuildAsync(ExpenseReport report, ExpenseItemEditorViewModel newItem, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var categories = await _categories.ListEnabledAsync(cancellationToken);
        var categoryById = (await _categories.GetAllAsync(cancellationToken)).ToDictionary(category => category.ItemId, StringComparer.Ordinal);
        var receiptIds = report.Items.Select(item => item.ReceiptAttachmentId).Where(id => !string.IsNullOrEmpty(id)).ToArray();
        var receipts = receiptIds.Length == 0 ? [] : await _attachments.GetAsync(receiptIds, cancellationToken);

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
        var summaries = refs.Count == 0 ? new Dictionary<RecordRef, RecordSummary>() : await _records.GetSummariesAsync(refs, cancellationToken);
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

        return new ExpenseReportViewModel
        {
            Report = report,
            Mine = string.Equals(report.UserId, user.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.Ordinal),
            CanEdit = await _access.CanEditAsync(user, report, cancellationToken),
            CanApproveExceptions = await _authorizationService.AuthorizeAsync(user, ExpensesPermissions.ApproveExpensePolicyExceptions),
            NewItem = newItem,
            Categories = [.. categories.Select(category => new SelectListItem(category.Name, category.ItemId, category.ItemId == newItem.CategoryId))],
            CategoryById = categoryById,
            ReceiptNames = receipts.ToDictionary(attachment => attachment.ItemId, attachment => attachment.FileName, StringComparer.Ordinal),
            SubjectTitles = subjectTitles,
            CanPickAgreements = _records.GetSource(AgreementKind) is not null,
            Currencies = await _currencies.GetSelectListAsync(newItem.Currency, cancellationToken),
        };
    }
}
