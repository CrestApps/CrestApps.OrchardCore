using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Inventory.ViewModels;

/// <summary>
/// The search and filter of Commerce › Requisitions.
/// </summary>
public class PurchaseRequisitionIndexOptions
{
    /// <summary>
    /// Gets or sets the start of a number, or a word of a title, to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the requisitions shown: a status, <c>all</c>, or empty for the open ones.
    /// </summary>
    public string Show { get; set; }

    [BindNever]
    public List<SelectListItem> Filters { get; set; } = [];
}

/// <summary>
/// Commerce › Requisitions.
/// </summary>
public class PurchaseRequisitionIndexViewModel
{
    public PurchaseRequisitionIndexOptions Options { get; set; }

    public AdminListContext List { get; set; }

    /// <summary>
    /// Gets or sets whether the user may start a requisition.
    /// </summary>
    public bool CanRequest { get; set; }

    /// <summary>
    /// Gets or sets whether the user manages every requisition, and so may order them.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets how many requisitions wait to be ordered.
    /// </summary>
    public int SubmittedCount { get; set; }
}

/// <summary>
/// A requisition as a row of the list.
/// </summary>
public class PurchaseRequisitionRowViewModel
{
    public PurchaseRequisition Requisition { get; set; }

    public bool CanEdit { get; set; }
}

/// <summary>
/// The editor of a purchase requisition, built by its display drivers.
/// </summary>
public class PurchaseRequisitionEditViewModel
{
    public string RequisitionId { get; set; }

    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the ticket the stock is for, as <c>Ticket:Id</c>, when the demand is a ticket.
    /// </summary>
    public string DemandTicket { get; set; }

    /// <summary>
    /// Gets or sets the customer account.
    /// </summary>
    public string AccountId { get; set; }

    public string Currency { get; set; }

    public string LocationId { get; set; }

    public DateTime? NeededBy { get; set; }

    public string Note { get; set; }

    public List<PurchaseRequisitionLineViewModel> Lines { get; set; } = [];

    public string[] AddStockItemIds { get; set; } = [];

    [BindNever]
    public PurchaseRequisition Requisition { get; set; }

    [BindNever]
    public IReadOnlyList<SelectListItem> Locations { get; set; } = [];

    [BindNever]
    public IReadOnlyList<SelectListItem> Currencies { get; set; } = [];

    [BindNever]
    public IReadOnlyList<SelectListItem> Suppliers { get; set; } = [];

    /// <summary>
    /// Gets or sets the account search endpoint, or <see langword="null"/> when the Accounts feature is off.
    /// </summary>
    [BindNever]
    public string AccountSearchEndpoint { get; set; }

    /// <summary>
    /// Gets or sets the chosen account, as the item selector reads it.
    /// </summary>
    [BindNever]
    public string AccountJson { get; set; } = "[]";

    [BindNever]
    public string SearchEndpoint { get; set; }

    /// <summary>
    /// Gets or sets whether a ticket can be picked as the demand: when Tickets is on.
    /// </summary>
    [BindNever]
    public bool CanPickTicket { get; set; }

    /// <summary>
    /// Gets or sets the address of the demand's page, or <see langword="null"/>.
    /// </summary>
    [BindNever]
    public string DemandUrl { get; set; }

    /// <summary>
    /// Gets or sets whether the user may change the requisition.
    /// </summary>
    [BindNever]
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets whether the user manages every requisition: picks suppliers, orders and delivers.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }

    [BindNever]
    public IShape Editor { get; set; }
}

/// <summary>
/// A line of a requisition as the editor posts it.
/// </summary>
public class PurchaseRequisitionLineViewModel
{
    public string LineId { get; set; }

    public int? Quantity { get; set; }

    public decimal? UnitCost { get; set; }

    public string SupplierAccountId { get; set; }

    public string Supplier { get; set; }

    public bool Remove { get; set; }

    /// <summary>
    /// Gets or sets the serial numbers of the units to deliver, one per line of text, for a serialized item.
    /// </summary>
    public string SerialNumbers { get; set; }
}
