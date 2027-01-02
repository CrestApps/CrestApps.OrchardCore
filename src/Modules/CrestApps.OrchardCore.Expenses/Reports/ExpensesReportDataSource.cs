using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Expenses.Reports;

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
