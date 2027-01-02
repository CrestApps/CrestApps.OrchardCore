namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A phase of a network.
/// </summary>
/// <param name="Id">The phase's id.</param>
/// <param name="ParentId">The phase it sits in, or <see langword="null"/>.</param>
public sealed record SchedulePhase(string Id, string ParentId = null);
