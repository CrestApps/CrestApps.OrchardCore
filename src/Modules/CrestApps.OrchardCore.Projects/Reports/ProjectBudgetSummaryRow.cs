using CrestApps.OrchardCore.Projects.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Projects.Reports;

/// <summary>
/// A row of the project budgets against actuals data set.
/// </summary>
/// <param name="Project">The project.</param>
/// <param name="Summary">Its budget against its actuals.</param>
public sealed record ProjectBudgetSummaryRow(Project Project, ProjectBudgetSummary Summary);
