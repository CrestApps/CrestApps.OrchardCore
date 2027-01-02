namespace CrestApps.OrchardCore.Projects.Core.AI;

/// <summary>
/// A work role a plan's task may ask for.
/// </summary>
/// <param name="Id">The role's id.</param>
/// <param name="Name">Its name.</param>
public sealed record ProjectPlanRole(string Id, string Name);
