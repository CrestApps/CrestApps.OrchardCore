using System.Linq.Expressions;
using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Expenses.Reports;

/// <summary>
/// A data set of the Expenses data source.
/// </summary>
public interface IExpensesReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The Expenses data source, for reports and data pipelines: the expense reports the reader may see (their own, or
/// everyone's with <see cref="ExpensesPermissions.ViewAllExpenses"/>), and their expenses with the amounts, which are
/// money and need <see cref="ExpensesPermissions.ViewAllExpenses"/>.
/// </summary>
public sealed class ExpensesReportDataSource : RecordDataSource, IDataSource
{
    private readonly IExpensesReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensesReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public ExpensesReportDataSource(IEnumerable<IExpensesReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>Gets the name of the data source.</summary>
    public static string Name => "Expenses";

    /// <summary>Gets the name people see.</summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ExpensesReportDataSource>("Expenses");

    /// <summary>Gets what the data source holds.</summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ExpensesReportDataSource>("The expense reports the reader may see, and the expenses on them with their amounts, categories, customers, projects and policy findings.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// One row per expense report the reader may see: number, title, person, status and days. No money: the amounts are
/// in <see cref="ExpenseItemsDataSet"/>.
/// </summary>
public sealed class ExpenseReportsDataSet : IndexedReportDataSet<ExpenseReport, ExpenseReportIndex>, IExpensesReportDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "ExpenseReports";

    /// <summary>The field of the report's id.</summary>
    public const string ReportIdField = "ReportId";

    private readonly IExpenseAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseReportsDataSet"/> class.
    /// </summary>
    public ExpenseReportsDataSet(ISession session, IAuthorizationService authorizationService, IExpenseAccessService access, IStringLocalizer<ExpenseReportsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Expense reports"], stringLocalizer["One row per expense report: its number, title, person, status, period, how many expenses it has, whether any is outside policy, and when it was submitted, decided and reimbursed."]),
            session,
            authorizationService,
            ExpensesConstants.CollectionName,
            ExpensesPermissions.SubmitExpenses)
    {
        _access = access;

        var S = stringLocalizer;
        var report = S["Expense report"].Value;

        AddField(ReportIdField, S["Report ID"], DataFieldType.Text, row => row.ItemId, report).Identifier();
        AddField(nameof(ExpenseReport.Number), S["Number"], DataFieldType.Text, row => row.Number, report);
        AddField(nameof(ExpenseReport.Title), S["Title"], DataFieldType.Text, row => row.Title, report);
        AddField(nameof(ExpenseReport.UserId), S["User ID"], DataFieldType.Text, row => row.UserId, report).Identifier();
        AddField(nameof(ExpenseReport.UserName), S["Person"], DataFieldType.Text, row => row.UserName, report);
        AddField(nameof(ExpenseReport.Status), S["Status"], DataFieldType.Text, row => row.Status.ToString(), report);
        AddField(nameof(ExpenseReport.PeriodStart), S["First day"], DataFieldType.Date, row => row.PeriodStart?.ToDateTime(TimeOnly.MinValue), report);
        AddField(nameof(ExpenseReport.PeriodEnd), S["Last day"], DataFieldType.Date, row => row.PeriodEnd?.ToDateTime(TimeOnly.MinValue), report);
        AddField("Expenses", S["Expenses"], DataFieldType.Integer, row => (long)(row.Items?.Count ?? 0), report);
        AddField(nameof(ExpenseReport.HasPolicyExceptions), S["Outside policy"], DataFieldType.Boolean, row => row.HasPolicyExceptions, report);
        AddField(nameof(ExpenseReport.CreatedUtc), S["Created"], DataFieldType.DateTime, row => row.CreatedUtc, report);
        AddField(nameof(ExpenseReport.SubmittedUtc), S["Submitted"], DataFieldType.DateTime, row => row.SubmittedUtc, report);
        AddField(nameof(ExpenseReport.DecidedUtc), S["Decided"], DataFieldType.DateTime, row => row.DecidedUtc, report);
        AddField(nameof(ExpenseReport.ReimbursedUtc), S["Reimbursed"], DataFieldType.DateTime, row => row.ReimbursedUtc, report);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<ExpenseReportIndex, DateTime>> Column)? DateColumn
        => (nameof(ExpenseReport.CreatedUtc), index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<ExpenseReportIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ExpenseReportIndex, string>>>(StringComparer.Ordinal)
        {
            [ReportIdField] = index => index.ItemId,
            [nameof(ExpenseReport.UserId)] = index => index.UserId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<ExpenseReportIndex> columns)
    {
        columns.Text(nameof(ExpenseReport.Status), nameof(ExpenseReportIndex.Status));
        columns.Text(nameof(ExpenseReport.Number), nameof(ExpenseReportIndex.Number));
    }

    /// <inheritdoc/>
    protected override Task<Func<IQueryIndex<ExpenseReportIndex>, IQueryIndex<ExpenseReportIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
        => ExpenseReportScope.RestrictAsync(_access, context, cancellationToken);
}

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

/// <summary>
/// An expense with its report.
/// </summary>
/// <param name="Report">The report.</param>
/// <param name="Item">The expense.</param>
public sealed record ExpenseItemRow(ExpenseReport Report, ExpenseItem Item);

/// <summary>
/// Limits a data set to the reports its reader may see.
/// </summary>
internal static class ExpenseReportScope
{
    public static async Task<Func<IQueryIndex<ExpenseReportIndex>, IQueryIndex<ExpenseReportIndex>>> RestrictAsync(IExpenseAccessService access, DataSourceContext context, CancellationToken cancellationToken)
    {
        if (await access.GetScopeAsync(context?.User, cancellationToken) is not { } scope)
        {
            return null;
        }

        if (scope.All)
        {
            return rows => rows;
        }

        var userId = scope.UserId;

        return rows => rows.Where(index => index.UserId == userId);
    }
}
