using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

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

/// <summary>The editor of an expense policy.</summary>
public class ExpensePolicyViewModel
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string CategoryId { get; set; }

    public string[] RoleNames { get; set; } = [];

    public decimal? LimitPerItem { get; set; }

    public decimal? LimitPerDay { get; set; }

    public decimal? ReceiptRequiredAbove { get; set; }

    public string AllowedCurrencies { get; set; }

    public bool Enabled { get; set; }

    [BindNever]
    public List<SelectListItem> Categories { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Roles { get; set; } = [];
}

/// <summary>The editor of a mileage rate.</summary>
public class MileageRateViewModel
{
    public string Name { get; set; }

    public DateOnly EffectiveFrom { get; set; }

    public decimal RatePerUnit { get; set; }

    public string Unit { get; set; }

    public string Currency { get; set; }
}

/// <summary>The editor of the expense settings.</summary>
public class ExpenseSettingsViewModel
{
    public int DuplicateWindowDays { get; set; }

    public string ReimbursementPayCodeId { get; set; }

    [BindNever]
    public List<SelectListItem> PayCodes { get; set; }
}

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

/// <summary>A list of expense reports: the person's own, or everyone's.</summary>
public class ExpenseReportListViewModel
{
    public bool Mine { get; set; }

    public ExpenseReportListOptions Options { get; set; } = new();

    public AdminListContext<ExpenseReport> List { get; set; }

    public bool CanApprove { get; set; }

    public bool CanExport { get; set; }
}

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

/// <summary>The editor of one expense on a report.</summary>
public class ExpenseItemEditorViewModel
{
    public string Id { get; set; }

    public DateOnly Date { get; set; }

    public string CategoryId { get; set; }

    public string Description { get; set; }

    public string Merchant { get; set; }

    public decimal? Quantity { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; }

    public ExpensePaymentMethod PaymentMethod { get; set; }

    public string AccountId { get; set; }

    public string AgreementId { get; set; }

    public string ProjectId { get; set; }

    public bool Billable { get; set; }

    public string Justification { get; set; }

    public IFormFile Receipt { get; set; }
}

/// <summary>The title of a new expense report.</summary>
public class NewExpenseReportViewModel
{
    public string Title { get; set; }
}

/// <summary>
/// The Expenses card of an agreement's editor.
/// </summary>
public class AgreementExpenseTermsViewModel
{
    public bool Billable { get; set; } = true;

    public decimal MarkupPercent { get; set; }

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public bool FixedPrice { get; set; }
}
