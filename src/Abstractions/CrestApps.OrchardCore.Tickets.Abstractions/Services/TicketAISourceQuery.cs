using System.Security.Claims;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// What sources are looked for.
/// </summary>
public sealed class TicketAISourceQuery
{
    /// <summary>Gets or sets the ticket.</summary>
    public ContentItem Ticket { get; set; }

    /// <summary>Gets or sets the user who asks.</summary>
    public ClaimsPrincipal User { get; set; }

    /// <summary>Gets or sets the words to look for: the ticket's subject and request.</summary>
    public string Text { get; set; }

    /// <summary>Gets or sets whether the result will be read by the customer, so internal sources are left out.</summary>
    public bool CustomerFacing { get; set; }

    /// <summary>Gets or sets how many to return at most.</summary>
    public int Take { get; set; } = 5;
}
