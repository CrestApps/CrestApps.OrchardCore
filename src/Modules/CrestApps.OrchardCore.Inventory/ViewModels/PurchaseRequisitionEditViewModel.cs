using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Inventory.ViewModels;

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
