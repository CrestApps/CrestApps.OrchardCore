namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// Who caused a change to a child tenant: a user of the parent tenant, or an automation such as a workflow.
/// </summary>
/// <param name="UserId">The user's identifier, or <see langword="null"/> for an automation.</param>
/// <param name="UserName">The user's name, or the name of the automation.</param>
/// <param name="IpAddress">The IP address of the user's request, or <see langword="null"/>.</param>
public sealed record HierarchyActor(string UserId, string UserName, string IpAddress = null);
