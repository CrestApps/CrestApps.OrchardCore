namespace CrestApps.OrchardCore.Tickets.Core.AI;

/// <summary>
/// Who an AI suggestion for a ticket is written for: whether they read internal notes and which accounts they see.
/// </summary>
public sealed class TicketAIViewer
{
    /// <summary>Gets or sets the user's id.</summary>
    public string UserId { get; set; }

    /// <summary>Gets or sets whether the user reads internal notes and internal sources (an agent).</summary>
    public bool SeesInternal { get; set; }

    /// <summary>
    /// Gets or sets the accounts the user sees, or <see langword="null"/> when the ticket permissions alone decide (an
    /// agent: the tickets offered were already checked one by one).
    /// </summary>
    public IReadOnlyCollection<string> AccountIds { get; set; }

    /// <summary>
    /// Returns whether the user sees an account's records.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public bool SeesAccount(string accountId)
        => AccountIds is null || (!string.IsNullOrEmpty(accountId) && AccountIds.Contains(accountId, StringComparer.Ordinal));
}
