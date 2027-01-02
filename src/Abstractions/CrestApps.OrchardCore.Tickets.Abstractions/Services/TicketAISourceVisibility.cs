namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Who may read a source.
/// </summary>
public enum TicketAISourceVisibility
{
    /// <summary>Everyone, customers included.</summary>
    Public,

    /// <summary>Agents only.</summary>
    Internal,

    /// <summary>The people of its account, and agents.</summary>
    Account,
}
