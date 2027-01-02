using CrestApps.OrchardCore.Integrations.Rmm.Models;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Integrations.Rmm.ViewModels;

/// <summary>
/// The alert list.
/// </summary>
public class RmmAlertListViewModel
{
    public RmmAlertListOptions Options { get; set; } = new();

    public AdminListContext<RmmAlert> List { get; set; }
}
