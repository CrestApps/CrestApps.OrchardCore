using CrestApps.OrchardCore.Projects.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Projects.Reports;

/// <summary>
/// A row of the project budgets data set.
/// </summary>
/// <param name="Project">The project.</param>
/// <param name="Line">The budget line.</param>
public sealed record ProjectBudgetLineRow(Project Project, ProjectBudgetLine Line);
