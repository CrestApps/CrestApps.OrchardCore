namespace CrestApps.OrchardCore.TimeTracker.Core.AI;

/// <summary>
/// Time already logged on a day.
/// </summary>
/// <param name="Subject">The record it was logged for, as <c>Kind:Id</c>, or <see langword="null"/>.</param>
/// <param name="StartUtc">When it started, in UTC.</param>
/// <param name="EndUtc">When it ended, in UTC, or <see langword="null"/> while it runs.</param>
public sealed record LoggedTime(string Subject, DateTime StartUtc, DateTime? EndUtc);
