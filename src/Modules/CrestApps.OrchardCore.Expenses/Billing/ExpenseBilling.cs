using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Expenses.Billing;

/// <summary>
/// Turns the approved, billable expenses of a report into billable items (plan M14 J, W9), once each: an expense's item
/// has an id made from the report and the expense, so approving, retrying or hearing the approval twice never bills it
/// twice. The items go to billing review, where the person who bills approves, adjusts or posts them with the rest of the
/// customer's work, and reach invoices through the Charges billable source; Expenses registers no billable source of its
/// own, so an expense is offered in one place only.
/// </summary>
/// <remarks>
/// The customer is the expense's agreement's account, else its project's, else the account chosen on it. An expense on
/// a fixed-price agreement or project, or on an agreement whose expense terms say expenses aren't billed, isn't billed.
/// The markup is the agreement's expense terms', else the category's. The price is in the agreement's (or project's)
/// currency when the expense was spent in it, else in the report's currency at the rate of the expense's day.
/// </remarks>
internal sealed class ExpenseBiller
{
    private readonly IBillableItemManager _items;
    private readonly ExpenseCategoryStore _categories;
    private readonly IServiceProvider _services;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public ExpenseBiller(
        IBillableItemManager items,
        ExpenseCategoryStore categories,
        IServiceProvider services,
        ILogger<ExpenseBiller> logger,
        IStringLocalizer<ExpenseBiller> stringLocalizer)
    {
        _items = items;
        _categories = categories;
        _services = services;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns the id of the billable item of an expense.
    /// </summary>
    public static string ItemIdOf(string reportId, string expenseId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"expense:{reportId}:{expenseId}"));
        const string alphabet = "0123456789abcdefghjkmnpqrstvwxyz";
        var id = new StringBuilder(26);

        for (var index = 0; index < 26; index++)
        {
            id.Append(alphabet[hash[index] % 32]);
        }

        return id.ToString();
    }

    /// <summary>
    /// Makes the billable items of a report's approved, billable expenses that have none yet.
    /// </summary>
    /// <returns>The billable item of each expense billed, by the expense's id.</returns>
    public async Task<IReadOnlyDictionary<string, string>> BillAsync(ExpenseReport report, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);

        var billed = new Dictionary<string, string>(StringComparer.Ordinal);

        if (report.Status is not (ExpenseReportStatus.Approved or ExpenseReportStatus.Reimbursed))
        {
            return billed;
        }

        var agreements = _services.GetService<IAgreementManager>();
        var projects = _services.GetService<IProjectService>();
        var records = _services.GetService<IRecordDirectory>();

        foreach (var expense in report.Items ?? [])
        {
            if (!expense.Billable || expense.Status != ExpenseItemStatus.Approved || !string.IsNullOrEmpty(expense.BillableItemId))
            {
                continue;
            }

            var project = string.IsNullOrEmpty(expense.ProjectId) || projects is null ? null : await projects.FindAsync(expense.ProjectId, cancellationToken);
            var agreementId = expense.AgreementId ?? project?.AgreementId;
            var agreement = string.IsNullOrEmpty(agreementId) || agreements is null ? null : await agreements.FindByIdAsync(agreementId, cancellationToken);
            var terms = agreement is not null && agreement.TryGet<AgreementExpenseTerms>(out var kept) ? kept : null;

            if (string.Equals(agreement?.Kind, AgreementKinds.FixedPrice, StringComparison.Ordinal)
                || terms is { Billable: false }
                || project?.BillingMethod == ProjectBillingMethod.FixedPrice)
            {
                continue;
            }

            var accountId = agreement?.AccountId ?? project?.AccountId ?? expense.AccountId;

            if (string.IsNullOrEmpty(accountId))
            {
                if (_logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("The billable expense {ExpenseId} of the report {ReportId} names no customer, so it isn't billed.", expense.Id, report.ItemId);
                }

                continue;
            }

            var id = ItemIdOf(report.ItemId, expense.Id);

            if (await _items.FindByIdAsync(id, cancellationToken) is not null)
            {
                billed[expense.Id] = id;

                continue;
            }

            var category = string.IsNullOrEmpty(expense.CategoryId) ? null : await _categories.FindByIdAsync(expense.CategoryId, cancellationToken);
            var billingCurrency = agreement?.Currency ?? project?.Currency;
            var inOwnCurrency = !string.IsNullOrEmpty(billingCurrency) && string.Equals(billingCurrency, expense.Currency, StringComparison.OrdinalIgnoreCase);
            var account = new RecordRef(PartyKinds.Account, accountId);
            var item = await _items.NewAsync(cancellationToken: cancellationToken);

            item.ItemId = id;
            item.Party = new PartyRef(PartyKinds.Account, accountId);
            item.PartyName = records is null ? null : (await records.GetSummariesAsync([account], cancellationToken)).GetValueOrDefault(account)?.Title;
            item.Kind = DocumentLineKind.Expense;
            item.Date = expense.Date;
            item.Description = Describe(expense);
            item.Quantity = 1m;
            item.UnitCost = inOwnCurrency ? expense.Amount : expense.ConvertedAmount;
            item.Currency = inOwnCurrency ? expense.Currency : report.Currency;
            item.MarkupPercent = terms?.MarkupPercent ?? category?.MarkupPercent ?? 0m;
            item.TaxCategoryCode = category?.TaxCategoryCode;
            item.SourceType = ExpensesConstants.BillableSourceType;
            item.SourceId = $"{report.ItemId}:{expense.Id}";
            item.Subject = project is not null ? new RecordRef(CrestApps.OrchardCore.Projects.ProjectsConstants.RecordKinds.Project, project.ItemId) : agreement is not null ? new RecordRef(AgreementsConstants.RecordKind, agreement.ItemId) : default;
            item.AgreementId = agreement?.ItemId;
            item.ProjectId = project?.ItemId;

            await _items.CreateAsync(item, cancellationToken);
            billed[expense.Id] = id;
        }

        return billed;
    }

    private string Describe(ExpenseItem expense)
    {
        var what = string.IsNullOrWhiteSpace(expense.Description) ? expense.CategoryName : $"{expense.CategoryName}: {expense.Description}";
        var day = expense.Date.ToString("d", CultureInfo.CurrentCulture);

        return string.IsNullOrWhiteSpace(expense.Merchant)
            ? S["{0} on {1}", what, day].Value
            : S["{0}, {1}, on {2}", what, expense.Merchant, day].Value;
    }
}

/// <summary>
/// Bills a report's billable expenses when it is approved, and records each expense's billable item on it.
/// </summary>
internal sealed class ExpenseBillingObserver : IExpenseObserver
{
    private readonly ExpenseBiller _biller;
    private readonly IServiceProvider _services;

    // The report service hears this observer, so it is read when the approval is heard, not when this is made.
    public ExpenseBillingObserver(ExpenseBiller biller, IServiceProvider services)
    {
        _biller = biller;
        _services = services;
    }

    public async Task OnApprovedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
    {
        var billed = await _biller.BillAsync(report, cancellationToken);

        if (billed.Count > 0)
        {
            await _services.GetRequiredService<IExpenseReportService>().RecordBillableItemsAsync(report.ItemId, billed, cancellationToken);
        }
    }
}
