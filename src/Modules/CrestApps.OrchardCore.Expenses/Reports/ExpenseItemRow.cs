using CrestApps.OrchardCore.Expenses.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Expenses.Reports;

/// <summary>
/// An expense with its report.
/// </summary>
/// <param name="Report">The report.</param>
/// <param name="Item">The expense.</param>
public sealed record ExpenseItemRow(ExpenseReport Report, ExpenseItem Item);
