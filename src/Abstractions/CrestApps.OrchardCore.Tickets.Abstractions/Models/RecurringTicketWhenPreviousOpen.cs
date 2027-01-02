namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// What a recurring ticket schedule does with an occurrence while the previous occurrence's ticket is still open.
/// </summary>
public enum RecurringTicketWhenPreviousOpen
{
    /// <summary>
    /// It opens the occurrence's ticket anyway.
    /// </summary>
    Create,

    /// <summary>
    /// It skips the occurrence.
    /// </summary>
    Skip,
}
