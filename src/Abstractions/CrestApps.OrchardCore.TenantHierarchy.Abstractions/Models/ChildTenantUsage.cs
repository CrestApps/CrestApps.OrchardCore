namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// What a child tenant counts for its plan, as its own meters say it.
/// </summary>
/// <param name="Kind">The kind of limit.</param>
/// <param name="Name">The name people see.</param>
/// <param name="Description">What is counted, and what happens at the limit.</param>
/// <param name="Used">What is used, as people read it, or <see langword="null"/> when it couldn't be counted.</param>
public sealed record ChildTenantUsage(string Kind, string Name, string Description, string Used);
