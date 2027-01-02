namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// A ticket query narrowed to what a user may view: per desk, every ticket, those of the user's teams, or those
/// assigned to the user.
/// </summary>
public sealed class TicketScopedQuery
{
    /// <summary>
    /// Gets the query.
    /// </summary>
    public TicketQuery Query { get; init; }

    /// <summary>
    /// Gets the desks whose every ticket may be viewed.
    /// </summary>
    public IReadOnlyList<string> AllDeskIds { get; init; } = [];

    /// <summary>
    /// Gets the desks whose tickets may be viewed when they belong to <see cref="TeamIds"/> or are assigned to the user.
    /// </summary>
    public IReadOnlyList<string> TeamDeskIds { get; init; } = [];

    /// <summary>
    /// Gets the desks whose tickets may be viewed when they are assigned to the user.
    /// </summary>
    public IReadOnlyList<string> AssignedDeskIds { get; init; } = [];

    /// <summary>
    /// Gets the user's teams.
    /// </summary>
    public IReadOnlyList<string> TeamIds { get; init; } = [];

    /// <summary>
    /// Gets the user's id.
    /// </summary>
    public string UserId { get; init; }

    /// <summary>
    /// Gets the only tickets to look among, or <see langword="null"/> for every ticket: those another search found, such
    /// as the ones whose service-level targets are due in a span of time.
    /// </summary>
    public IReadOnlyList<string> TicketIds { get; init; }

    /// <summary>
    /// Gets the only people whose tickets to look among, as <c>Kind:Id</c>, or <see langword="null"/> for everyone: those a
    /// search by name found. An account stands for everyone at it.
    /// </summary>
    public IReadOnlyList<string> Requesters { get; init; }

    /// <summary>
    /// Gets words that the name of a requester kept as a contact may have as well, besides the people of
    /// <see cref="Requesters"/>, or <see langword="null"/>. It only widens <see cref="Requesters"/>.
    /// </summary>
    public string RequesterName { get; init; }
}
