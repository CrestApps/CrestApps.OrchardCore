using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The editor of a draft estimate: the invoice editor's header and lines, with the offer's own fields.
/// </summary>
public class EstimateEditViewModel : InvoiceEditViewModel
{
    /// <summary>
    /// Gets or sets the managed currencies to choose from, or null to type the code, without Products or managed currencies.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Currencies { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    public decimal? DepositPercent { get; set; }

    public decimal? DepositAmount { get; set; }

    public EstimateConversion OnAcceptance { get; set; }

    public bool CanSend { get; set; }

    /// <summary>
    /// Gets or sets what the lines editor offers for the estimate's own line options.
    /// </summary>
    public EstimateLinesEditorOptions QuoteOptions { get; set; }

    /// <summary>
    /// Gets or sets the recurring totals from the last calculation, shown only.
    /// </summary>
    public IList<EstimateRecurringTotal> RecurringTotals { get; set; } = [];

    /// <summary>
    /// Gets or sets the cards other modules add to the editor, from the display drivers of <see cref="Estimate"/>.
    /// </summary>
    [BindNever]
    public IShape Extensions { get; set; }
}

public class EstimatesAdminIndexOptions
{
    public string Search { get; set; }

    public EstimateStatus? Status { get; set; }

    public List<SelectListItem> Statuses { get; set; }
}

public class EstimatesAdminIndexViewModel
{
    public EstimatesAdminIndexOptions Options { get; set; } = new();

    public AdminListContext List { get; set; }

    public bool CanCreate { get; set; }
}

/// <summary>
/// A row of the estimates list.
/// </summary>
public class EstimateRowViewModel
{
    public Estimate Estimate { get; set; }

    public string BillToName { get; set; }

    public bool CanEdit { get; set; }
}

/// <summary>
/// An estimate's admin page.
/// </summary>
public class EstimateDetailViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether it can still be declined, canceled or revised, as far as its modules say.
    /// </summary>
    public bool CanClose { get; set; }

    public Estimate Estimate { get; set; }

    public BusinessDocument Document { get; set; }

    public string ShareUrl { get; set; }

    public bool CanManage { get; set; }

    public bool CanEmail { get; set; }

    public bool CanConvertDeposit { get; set; }

    public IReadOnlyDictionary<string, decimal> InvoicedPercents { get; set; } = new Dictionary<string, decimal>();

    /// <summary>
    /// Gets or sets the lines the estimate's invoices bill: not those of a section that became an order.
    /// </summary>
    public IReadOnlyList<DocumentLine> LinesToInvoice { get; set; } = [];

    public IReadOnlyList<Invoice> Invoices { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the person may see what the lines cost and the margin.
    /// </summary>
    public bool CanSeeCost { get; set; }

    /// <summary>
    /// Gets or sets whether the person may approve or reject estimates waiting for approval.
    /// </summary>
    public bool CanApprove { get; set; }

    /// <summary>
    /// Gets or sets the page of the approval request the estimate waits in, or <see langword="null"/> when it is decided
    /// on its own page.
    /// </summary>
    public string ApprovalUrl { get; set; }

    /// <summary>
    /// Gets or sets the estimate's margin and discount; its amounts are shown only with <see cref="CanSeeCost"/>.
    /// </summary>
    public CrestApps.OrchardCore.Invoicing.Services.EstimateMargin Margin { get; set; }

    /// <summary>
    /// Gets or sets whether the estimate's offer, as it is, was approved.
    /// </summary>
    public bool IsApproved { get; set; }

    /// <summary>
    /// Gets or sets the sections of an accepted estimate, with what they were or can be turned into.
    /// </summary>
    public IReadOnlyList<EstimateSectionConversionViewModel> Sections { get; set; } = [];

    /// <summary>
    /// Gets or sets the names people see for the conversion targets, by target.
    /// </summary>
    public IReadOnlyDictionary<string, string> TargetNames { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets what other modules add to the page, from the display drivers of <see cref="Estimate"/>.
    /// </summary>
    public IShape Extensions { get; set; }
}

/// <summary>
/// A section of an accepted estimate on its page: what it was turned into, or the targets that can make something of it.
/// </summary>
public class EstimateSectionConversionViewModel
{
    public EstimateSection Section { get; set; }

    public EstimateConversionRecord Conversion { get; set; }

    /// <summary>
    /// Gets or sets the record the section was turned into, for its link, when its kind is one records link to.
    /// </summary>
    public CrestApps.OrchardCore.Records.RecordSummary Record { get; set; }

    public IReadOnlyList<string> Targets { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the section became an order, so the estimate's invoice leaves it out.
    /// </summary>
    public bool IsOrdered { get; set; }

    /// <summary>
    /// Gets or sets whether the section should have become an order and didn't, and no invoice bills it either.
    /// </summary>
    public bool IsOnNeither { get; set; }
}

/// <summary>
/// An estimate's public page.
/// </summary>
public class EstimatePublicViewModel
{
    /// <summary>
    /// Gets or sets the SHA-256 of what the page shows, which comes back with an acceptance, so a customer never accepts
    /// another text than the one they read.
    /// </summary>
    public string DocumentSha256 { get; set; }

    public Estimate Estimate { get; set; }

    public BusinessDocument Document { get; set; }

    public string Token { get; set; }

    public string PdfUrl { get; set; }

    public bool CanAnswer { get; set; }

    public bool IsExpired { get; set; }

    /// <summary>
    /// Gets or sets the statement shown next to the accept button, or <see langword="null"/> when the estimate has no terms
    /// to agree to. The evidence of an acceptance keeps it.
    /// </summary>
    public string AcceptanceStatement { get; set; }
}
