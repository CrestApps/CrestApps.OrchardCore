using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// One piece of work a person did.
/// </summary>
/// <param name="UserId">The person who did it.</param>
/// <param name="Kind">What it was, such as TicketReply, Call or CalendarEvent.</param>
/// <param name="Subject">The record it was for, such as a ticket or a project task.</param>
/// <param name="StartUtc">When it started, in UTC.</param>
/// <param name="EndUtc">When it ended, in UTC, or <see langword="null"/> for a moment, such as one reply.</param>
/// <param name="Title">What it was about.</param>
public sealed record TimeActivity(string UserId, string Kind, RecordRef Subject, DateTime StartUtc, DateTime? EndUtc, string Title);
