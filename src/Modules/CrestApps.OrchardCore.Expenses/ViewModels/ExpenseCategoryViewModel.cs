using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Expenses.ViewModels;

/// <summary>The editor of an expense category.</summary>
public class ExpenseCategoryViewModel
{
    public string Name { get; set; }

    public string Description { get; set; }

    public ExpenseCategoryKind Kind { get; set; }

    public string GlCode { get; set; }

    public string TaxCategoryCode { get; set; }

    public bool BillableByDefault { get; set; }

    public decimal? ReceiptRequiredAbove { get; set; }

    public decimal? DailyAllowance { get; set; }

    public decimal? MarkupPercent { get; set; }

    public bool Enabled { get; set; }

    [BindNever]
    public List<SelectListItem> Kinds { get; set; } = [];
}
