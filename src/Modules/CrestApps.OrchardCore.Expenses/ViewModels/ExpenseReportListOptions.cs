using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Expenses.ViewModels;

/// <summary>The filter of the expense report lists.</summary>
public class ExpenseReportListOptions
{
    public string Search { get; set; }

    public ExpenseReportStatus? Status { get; set; }

    public bool PolicyExceptionsOnly { get; set; }

    public string BulkAction { get; set; }

    [BindNever]
    public List<SelectListItem> Statuses { get; set; } = [];

    [BindNever]
    public List<SelectListItem> BulkActions { get; set; } = [];
}
