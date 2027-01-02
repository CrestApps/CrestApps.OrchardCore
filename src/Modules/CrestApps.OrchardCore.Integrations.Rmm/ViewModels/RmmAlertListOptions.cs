using CrestApps.OrchardCore.Integrations.Rmm.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Integrations.Rmm.ViewModels;

/// <summary>
/// The filters of the alert list.
/// </summary>
public class RmmAlertListOptions
{
    /// <summary>
    /// Gets or sets words of the alert's title, its device's name, its key or its severity.
    /// </summary>
    public string Search { get; set; }

    public string ConnectionId { get; set; }

    public RmmAlertStatus? Status { get; set; }

    [BindNever]
    public List<SelectListItem> Connections { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Statuses { get; set; } = [];
}
