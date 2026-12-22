using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// Names the child tenants an automation changes: one by its name, those of an owner, or one by both.
/// </summary>
/// <param name="Name">The tenant name, the address (slug) or the entry identifier of one child tenant, or <see langword="null"/>.</param>
/// <param name="Owner">The record the child tenants belong to, or an empty reference.</param>
/// <param name="AllOfOwner">Whether every child tenant of the owner is changed when it has more than one.</param>
public sealed record ChildTenantTarget(string Name, RecordRef Owner, bool AllOfOwner = false);
