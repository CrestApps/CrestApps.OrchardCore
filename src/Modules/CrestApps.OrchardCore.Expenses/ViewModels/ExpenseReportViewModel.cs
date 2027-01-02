using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Expenses.ViewModels;

/// <summary>An expense report's page.</summary>
public class ExpenseReportViewModel
{
    public string ApprovalUrl { get; set; }

    public ExpenseReport Report { get; set; }

    public bool Mine { get; set; }

    public bool CanEdit { get; set; }

    public bool CanApprove { get; set; }

    public bool CanApproveExceptions { get; set; }

    public ExpenseItemEditorViewModel NewItem { get; set; }

    public List<SelectListItem> Categories { get; set; } = [];

    public Dictionary<string, ExpenseCategory> CategoryById { get; set; } = [];

    public Dictionary<string, string> ReceiptNames { get; set; } = [];

    public Dictionary<string, string> SubjectTitles { get; set; } = [];

    /// <summary>
    /// Gets or sets where the expense form's customer picker searches accounts, or null when Accounts is off.
    /// </summary>
    public string AccountSearchUrl { get; set; }

    /// <summary>
    /// Gets or sets whether agreements can be picked, which needs the Agreements module's record source.
    /// </summary>
    public bool CanPickAgreements { get; set; }

    /// <summary>
    /// Gets or sets the managed currencies an expense can be in, or null to type the code, without Products or managed
    /// currencies.
    /// </summary>
    public IReadOnlyList<SelectListItem> Currencies { get; set; }
}
