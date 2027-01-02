namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// An Orchard Core feature profile of the platform: a set of rules that says which features a tenant may turn on.
/// </summary>
/// <param name="Id">The identifier, which tenant settings hold.</param>
/// <param name="Name">The name people see.</param>
public sealed record TenantFeatureProfile(string Id, string Name);
