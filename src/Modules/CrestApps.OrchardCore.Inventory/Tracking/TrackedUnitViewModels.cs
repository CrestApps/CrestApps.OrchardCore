using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// The search and filter of Commerce › Serial Numbers.
/// </summary>
public class TrackedUnitIndexOptions
{
    /// <summary>
    /// Gets or sets the start of a serial or lot number to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the units shown: <c>InStock</c>, <c>Issued</c>, or empty for every one.
    /// </summary>
    public string Show { get; set; }

    [BindNever]
    public List<SelectListItem> Filters { get; set; } = [];
}

/// <summary>
/// Commerce › Serial Numbers.
/// </summary>
public class TrackedUnitIndexViewModel
{
    public TrackedUnitIndexOptions Options { get; set; }

    public AdminListContext List { get; set; }
}

/// <summary>
/// A serial number or lot as a row of the list.
/// </summary>
public class TrackedUnitRowViewModel
{
    public TrackedUnit Unit { get; set; }

    public string LocationName { get; set; }
}

/// <summary>
/// The page of a serial number or lot, built by its display drivers.
/// </summary>
public class TrackedUnitEditViewModel
{
    public string UnitId { get; set; }

    public string Note { get; set; }

    public DateTime? ExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets how many units of a lot to issue.
    /// </summary>
    public int? IssueQuantity { get; set; }

    /// <summary>
    /// Gets or sets the customer account the units go to.
    /// </summary>
    public string IssueAccountId { get; set; }

    /// <summary>
    /// Gets or sets why they are issued.
    /// </summary>
    public string IssueReason { get; set; }

    [BindNever]
    public TrackedUnit Unit { get; set; }

    [BindNever]
    public string LocationName { get; set; }

    [BindNever]
    public bool CanManage { get; set; }

    [BindNever]
    public string AccountSearchEndpoint { get; set; }

    /// <summary>
    /// Gets or sets the names of the accounts of the unit's issues, by id.
    /// </summary>
    [BindNever]
    public IReadOnlyDictionary<string, string> AccountNames { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the names of the stock locations, by id, for the unit's moves.
    /// </summary>
    [BindNever]
    public IReadOnlyDictionary<string, string> LocationNames { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the address of the asset the unit became, or <see langword="null"/>.
    /// </summary>
    [BindNever]
    public string AssetUrl { get; set; }

    [BindNever]
    public IShape Editor { get; set; }
}
