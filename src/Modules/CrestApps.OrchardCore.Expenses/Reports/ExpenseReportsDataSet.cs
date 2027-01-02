using System.Linq.Expressions;
using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Expenses.Reports;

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
