namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A dependency of a task of a network.
/// </summary>
/// <param name="TaskId">The predecessor.</param>
/// <param name="Type">How the tasks are linked.</param>
/// <param name="LagMinutes">The lag, in working minutes; negative is a lead.</param>
public sealed record ScheduleLink(string TaskId, ProjectDependencyType Type = ProjectDependencyType.FinishToStart, int LagMinutes = 0);
