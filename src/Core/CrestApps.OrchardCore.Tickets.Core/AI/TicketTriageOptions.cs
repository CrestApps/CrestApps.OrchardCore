namespace CrestApps.OrchardCore.Tickets.Core.AI;

/// <summary>
/// The labels a triage may choose from, with the guides that say when each applies.
/// </summary>
public sealed class TicketTriageOptions
{
    /// <summary>Gets or sets the categories.</summary>
    public List<TicketAIOption> Categories { get; set; } = [];

    /// <summary>Gets or sets the priorities, least urgent first.</summary>
    public List<TicketAIOption> Priorities { get; set; } = [];

    /// <summary>Gets or sets the desks the user may file tickets in.</summary>
    public List<TicketAIOption> Desks { get; set; } = [];

    /// <summary>Gets or sets when each priority applies.</summary>
    public string PriorityGuide { get; set; }

    /// <summary>Gets or sets which desk takes what.</summary>
    public string DeskGuide { get; set; }
}
