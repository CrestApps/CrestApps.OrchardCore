namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// A generated ticket. A benchmark maps it onto the Tickets module's ticket record. Tickets are numbered in the order
/// they were created, over the two years before <see cref="ProfessionalServicesReferenceDataGenerator.AnchorUtc"/>.
/// </summary>
public sealed record GeneratedTicket
{
    /// <summary>
    /// Gets the zero-based position of the record within its kind.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets the stable identifier, such as <c>tkt-0000001</c>.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the ticket number, starting at 1.
    /// </summary>
    public int Number { get; init; }

    /// <summary>
    /// Gets the identifier of the account the ticket is for.
    /// </summary>
    public string AccountId { get; init; }

    /// <summary>
    /// Gets the desk, one of <see cref="ProfessionalServicesReferenceVocabulary.Desks"/>.
    /// </summary>
    public string DeskId { get; init; }

    /// <summary>
    /// Gets the identifier of the assigned staff member, or <see langword="null"/> when the ticket is unassigned.
    /// </summary>
    public string AssigneeStaffId { get; init; }

    /// <summary>
    /// Gets the title.
    /// </summary>
    public string Title { get; init; }

    /// <summary>
    /// Gets the status, one of <see cref="ProfessionalServicesReferenceVocabulary.TicketStatuses"/>.
    /// </summary>
    public string Status { get; init; }

    /// <summary>
    /// Gets the priority, one of <see cref="ProfessionalServicesReferenceVocabulary.TicketPriorities"/>.
    /// </summary>
    public string Priority { get; init; }

    /// <summary>
    /// Gets when the ticket was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; init; }

    /// <summary>
    /// Gets when the ticket was resolved or closed, in UTC, or <see langword="null"/> while it is open.
    /// </summary>
    public DateTime? ClosedUtc { get; init; }
}
