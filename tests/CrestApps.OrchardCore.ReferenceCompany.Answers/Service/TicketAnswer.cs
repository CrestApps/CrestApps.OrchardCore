namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// How a ticket stands at the company's moment.
/// </summary>
/// <param name="Key">The ticket's key.</param>
/// <param name="Desk">The desk's key.</param>
/// <param name="Status"><c>New</c>, <c>Open</c>, <c>Pending</c>, <c>OnHold</c>, <c>Solved</c> or <c>Closed</c>.</param>
/// <param name="Priority">The priority's key.</param>
/// <param name="Assignee">The key of the person it is assigned to, or <see langword="null"/>.</param>
/// <param name="Targets">Its targets, in the order they started.</param>
public sealed record TicketAnswer(string Key, string Desk, string Status, string Priority, string Assignee, IReadOnlyList<TicketTarget> Targets)
{
    /// <summary>
    /// Gets a value indicating whether somebody still has to do something about it.
    /// </summary>
    public bool IsOpen => Status is not ("Solved" or "Closed");

    /// <summary>
    /// Gets the targets whose time passed before they were met, whatever happened to them since.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns>The targets.</returns>
    public IReadOnlyList<TicketTarget> Missed(DateTime now)
        => [.. Targets.Where(target => target.MissedAt is not null || (target.State == "Running" && target.DueAt < now))];

    /// <summary>
    /// Gets the targets that are missed when nothing is done before a moment later today. Those missed already are not among them.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <param name="before">The moment later today.</param>
    /// <returns>The targets.</returns>
    public IReadOnlyList<TicketTarget> MissedBefore(DateTime now, DateTime before)
        => [.. Targets.Where(target => target.State == "Running" && target.MissedAt is null && target.DueAt >= now && target.DueAt < before)];
}
