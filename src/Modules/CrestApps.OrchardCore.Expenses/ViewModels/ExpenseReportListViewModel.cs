using CrestApps.OrchardCore.Expenses.Models;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Expenses.ViewModels;

/// <summary>A list of expense reports: the person's own, or everyone's.</summary>
public class ExpenseReportListViewModel
{
    public bool Mine { get; set; }

    public ExpenseReportListOptions Options { get; set; } = new();

    public AdminListContext<ExpenseReport> List { get; set; }

    public bool CanApprove { get; set; }

    public bool CanExport { get; set; }
}
