using System.Linq.Expressions;
using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Expenses.Reports;

/// <summary>
/// One row per expense: its report, person, day, category, merchant, amounts in its own and the report's currency,
/// how it was paid, the customer, agreement and project it is for, whether it is billable and billed, and its policy
/// findings. It is money, so it needs <see cref="ExpensesPermissions.ViewAllExpenses"/>.
/// </summary>
public sealed class ExpenseItemsDataSet : IndexedReportDataSet<ExpenseReport, ExpenseReportIndex, ExpenseItemRow>, IExpensesReportDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "ExpenseItems";

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseItemsDataSet"/> class.
    /// </summary>
    public ExpenseItemsDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<ExpenseItemsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Expenses"], stringLocalizer["One row per expense: its report, person, day, category, merchant, amount in its own currency and converted, how it was paid, the customer, agreement and project it is for, whether it is billable and billed, and its policy findings."]),
            session,
            authorizationService,
            ExpensesConstants.CollectionName,
            ExpensesPermissions.ViewAllExpenses)
    {
        var S = stringLocalizer;
        var expense = S["Expense"].Value;
        var money = S["Money"].Value;

        AddField("ExpenseId", S["Expense ID"], DataFieldType.Text, row => row.Item.Id, expense).Identifier();
        AddField(ExpenseReportsDataSet.ReportIdField, S["Report ID"], DataFieldType.Text, row => row.Report.ItemId, expense)
            .Identifier(new DataFieldReference(ExpensesReportDataSource.Name, ExpenseReportsDataSet.DataSetName, ExpenseReportsDataSet.ReportIdField));
        AddField("ReportNumber", S["Report number"], DataFieldType.Text, row => row.Report.Number, expense);
        AddField("Status", S["Report status"], DataFieldType.Text, row => row.Report.Status.ToString(), expense);
        AddField("ItemStatus", S["Expense status"], DataFieldType.Text, row => row.Item.Status.ToString(), expense);
        AddField(nameof(ExpenseReport.UserName), S["Person"], DataFieldType.Text, row => row.Report.UserName, expense);
        AddField(nameof(ExpenseItem.Date), S["Day"], DataFieldType.Date, row => row.Item.Date.ToDateTime(TimeOnly.MinValue), expense);
        AddField(nameof(ExpenseItem.CategoryName), S["Category"], DataFieldType.Text, row => row.Item.CategoryName, expense);
        AddField(nameof(ExpenseItem.Description), S["Description"], DataFieldType.Text, row => row.Item.Description, expense);
        AddField(nameof(ExpenseItem.Merchant), S["Merchant"], DataFieldType.Text, row => row.Item.Merchant, expense);
        AddField(nameof(ExpenseItem.PaymentMethod), S["Paid by"], DataFieldType.Text, row => row.Item.PaymentMethod.ToString(), expense);
        AddField(nameof(ExpenseItem.AccountId), S["Account ID"], DataFieldType.Text, row => row.Item.AccountId, expense).Identifier();
        AddField(nameof(ExpenseItem.AgreementId), S["Agreement ID"], DataFieldType.Text, row => row.Item.AgreementId, expense).Identifier();
        AddField(nameof(ExpenseItem.ProjectId), S["Project ID"], DataFieldType.Text, row => row.Item.ProjectId, expense).Identifier();
        AddField(nameof(ExpenseItem.Billable), S["Billable"], DataFieldType.Boolean, row => row.Item.Billable, expense);
        AddField("Billed", S["Billed"], DataFieldType.Boolean, row => !string.IsNullOrEmpty(row.Item.BillableItemId), expense);
        AddField("PolicyFindings", S["Policy findings"], DataFieldType.Text, row => row.Item.PolicyFlags is { Count: > 0 } flags ? string.Join(", ", flags) : null, expense);
        AddField("PossibleDuplicate", S["Possible duplicate"], DataFieldType.Boolean, row => !string.IsNullOrEmpty(row.Item.PossibleDuplicateOf), expense);
        AddField(nameof(ExpenseReport.CreatedUtc), S["Created"], DataFieldType.DateTime, row => row.Report.CreatedUtc, expense);

        AddField(nameof(ExpenseItem.Currency), S["Currency"], DataFieldType.Text, row => row.Item.Currency, money);
        AddField(nameof(ExpenseItem.Amount), S["Amount"], DataFieldType.Decimal, row => row.Item.Amount, money).Description = S["In the expense's own currency."].Value;
        AddField(nameof(ExpenseItem.ExchangeRate), S["Exchange rate"], DataFieldType.Decimal, row => row.Item.ExchangeRate, money);
        AddField("ReportCurrency", S["Report currency"], DataFieldType.Text, row => row.Report.Currency, money);
        AddField(nameof(ExpenseItem.ConvertedAmount), S["Converted amount"], DataFieldType.Decimal, row => row.Item.ConvertedAmount, money).Description = S["In the report's currency, at the rate on the expense's day."].Value;
        AddField(nameof(ExpenseItem.TaxAmount), S["Tax"], DataFieldType.Decimal, row => row.Item.TaxAmount, money);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<ExpenseReportIndex, DateTime>> Column)? DateColumn
        => (nameof(ExpenseReport.CreatedUtc), index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<ExpenseReportIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ExpenseReportIndex, string>>>(StringComparer.Ordinal)
        {
            [ExpenseReportsDataSet.ReportIdField] = index => index.ItemId,
        };

    /// <inheritdoc/>
    protected override IEnumerable<ExpenseItemRow> GetRows(ExpenseReport document)
        => (document.Items ?? []).Select(item => new ExpenseItemRow(document, item));
}
