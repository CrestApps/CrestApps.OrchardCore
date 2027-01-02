namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// One target of a ticket: how it stands at the company's moment.
/// </summary>
/// <param name="Metric">What has to happen: <c>FirstResponse</c>, <c>NextResponse</c> or <c>Resolution</c>.</param>
/// <param name="State"><c>Running</c>, <c>Paused</c>, <c>Completed</c> or <c>Cancelled</c>.</param>
/// <param name="DueAt">When it is due, or was when it ended, in the company's time zone. <see langword="null"/> while it is paused: the time it has left counts again when the customer answers.</param>
/// <param name="EndedAt">When it was met or dropped.</param>
/// <param name="MissedAt">When its time passed before the ticket was answered, put on wait or dropped, or <see langword="null"/>. One that is running and late now is not in here; <see cref="TicketAnswer.Missed"/> has both.</param>
public sealed record TicketTarget(string Metric, string State, DateTime? DueAt, DateTime? EndedAt, DateTime? MissedAt);
