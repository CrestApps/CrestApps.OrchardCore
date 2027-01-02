using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// The editor of an escalation chain.
/// </summary>
public class TicketEscalationChainViewModel
{
    public string Name { get; set; }

    public string DeskId { get; set; }

    public bool Enabled { get; set; }

    public List<TicketEscalationStepViewModel> Steps { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Desks { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Metrics { get; set; } = [];

    [BindNever]
    public List<string> Roles { get; set; } = [];
}
