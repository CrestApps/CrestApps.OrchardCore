using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The search, filters and bulk action of the billing review queue.
/// </summary>
public class BillingReviewIndexOptions
{
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the states shown: <c>Open</c> (waiting and approved, the default), a <see cref="BillableReviewState"/>
    /// name, or <c>All</c>.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the customer, as <c>Kind:Id</c>.
    /// </summary>
    public string Party { get; set; }

    public string Agreement { get; set; }

    public string Project { get; set; }

    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the month, as <c>yyyy-MM</c>.
    /// </summary>
    public string Period { get; set; }

    public string BulkAction { get; set; }

    /// <summary>
    /// Gets or sets why, for a bulk action that records a reason.
    /// </summary>
    public string Reason { get; set; }

    [BindNever]
    public List<SelectListItem> States { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Parties { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Agreements { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Projects { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Sources { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Periods { get; set; } = [];

    [BindNever]
    public List<SelectListItem> BulkActions { get; set; } = [];
}

/// <summary>
/// The billing review queue.
/// </summary>
public class BillingReviewIndexViewModel
{
    public BillingReviewIndexOptions Options { get; set; } = new();

    public AdminListContext List { get; set; }

    /// <summary>
    /// Gets or sets whether the user may post.
    /// </summary>
    public bool CanPost { get; set; }

    /// <summary>
    /// Gets or sets what the listed items come to, by currency.
    /// </summary>
    public IReadOnlyList<(string Currency, decimal Amount, int Count)> Totals { get; set; } = [];
}

/// <summary>
/// A row of the billing review queue: the item and the names of what it is for.
/// </summary>
public sealed class BillingReviewRow
{
    public BillableItem Item { get; set; }

    public string AgreementTitle { get; set; }

    public string ProjectTitle { get; set; }

    public string SubjectTitle { get; set; }

    public string SubjectUrl { get; set; }

    public bool CanPost { get; set; }
}

/// <summary>
/// The review page of one billable item: what it is, its history, and the adjustment form.
/// </summary>
public class BillingReviewItemViewModel
{
    [BindNever]
    public BillableItem Item { get; set; }

    [BindNever]
    public BillingReviewRow Row { get; set; }

    [BindNever]
    public bool CanAdjustRates { get; set; }

    [BindNever]
    public bool CanPost { get; set; }

    public decimal? Quantity { get; set; }

    public decimal? UnitPrice { get; set; }

    public string Description { get; set; }

    public string Reason { get; set; }

    public DateOnly? DeferUntil { get; set; }
}

/// <summary>
/// The posting page: the cut-off day and what it would post.
/// </summary>
public class BillingPostViewModel
{
    public DateOnly CutOffDate { get; set; }

    /// <summary>
    /// Gets or sets the cut-off day the page showed what is posted for.
    /// </summary>
    public DateOnly? PreviewedCutOffDate { get; set; }

    /// <summary>
    /// Gets or sets the fingerprint of the items the page showed: posting posts exactly those, or refuses when they
    /// changed.
    /// </summary>
    public string PreviewToken { get; set; }

    [BindNever]
    public IReadOnlyList<(string PartyName, string Currency, int Count, decimal Amount)> Preview { get; set; } = [];

    [BindNever]
    public int WaitingCount { get; set; }
}

/// <summary>
/// The editor of a posting rule.
/// </summary>
public class BillingPostingRuleViewModel
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string SourceType { get; set; }

    public decimal? MaximumAmount { get; set; }

    public bool PostImmediately { get; set; }

    public bool Enabled { get; set; }

    [BindNever]
    public List<SelectListItem> Sources { get; set; } = [];
}

/// <summary>
/// The billing review card of Settings &gt; Invoicing, and of Settings &gt; PSA.
/// </summary>
public class BillingReviewSettingsViewModel
{
    public string DefaultGroupingPolicy { get; set; }

    public int DefaultCutOffDays { get; set; }

    [BindNever]
    public List<SelectListItem> Policies { get; set; } = [];
}

/// <summary>
/// The invoice grouping card of an account's editor.
/// </summary>
public class AccountInvoiceGroupingViewModel
{
    public string InvoiceGroupingPolicy { get; set; }

    [BindNever]
    public List<SelectListItem> Policies { get; set; } = [];
}
