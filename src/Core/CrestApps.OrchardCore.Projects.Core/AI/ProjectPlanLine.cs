namespace CrestApps.OrchardCore.Projects.Core.AI;

/// <summary>
/// A line of a quote's scope the plan reads.
/// </summary>
/// <param name="Name">The line's name.</param>
/// <param name="Description">Its description.</param>
/// <param name="Hours">Its hours, when it is labor.</param>
/// <param name="WorkRoleId">Its work role.</param>
public sealed record ProjectPlanLine(string Name, string Description, decimal? Hours, string WorkRoleId);
