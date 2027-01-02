namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// A work role people can pick on a time entry.
/// </summary>
/// <param name="Id">The work role's id.</param>
/// <param name="Name">The name people see.</param>
/// <param name="Active">Whether it can be chosen for new time.</param>
public sealed record TimeEntryWorkRole(string Id, string Name, bool Active);
